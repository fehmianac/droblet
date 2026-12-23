using Domain.Entity;
using Domain.Entity.Base;
using Domain.Manager;
using Domain.Enum;
using Domain.Options;
using Domain.Services;
using Infrastructure.Services.Integration;
using Infrastructure.Services.Store;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Ops.Commands;

/// <summary>
/// catalog-image-check [--brand id] [--max 200]: reads the first image of every live catalog product the way the try-on does
/// (same reader: allowed hosts, redirects inside them, the JPEG retry after AVIF) and lists the ones it cannot use, with the
/// host and the reason. Request 2026-12-23 (P0, Lululemon try-ons failed before any AI call). Read only; no AI; allowed on prod.
/// </summary>
internal static class CatalogImageCheckCommand
{
    public const int DefaultMax = 200;
    public const int MaxProducts = 5000;

    public static async Task<int> RunAsync(IServiceProvider services, OpsArguments args, OpsOutput output, CancellationToken ct)
    {
        var repository = services.GetRequiredService<IRepository>();
        var lookup = services.GetRequiredService<ICatalogProductLookup>() as CatalogProductLookup
            ?? throw new InvalidOperationException("the catalog product lookup is not the HTTP reader");
        // --transcode: read the way the TryOn worker does, AVIF / HEIC converted to WebP (MagickImageTranscoder).
        if (args.Flag("transcode"))
            lookup = new CatalogProductLookup(services.GetRequiredService<ICatalogService>(), services.GetRequiredService<IRequestLanguage>(),
                CatalogProductLookup.CreateImageClient(), services.GetRequiredService<IOptionsMonitor<CatalogOptions>>(),
                services.GetRequiredService<Microsoft.Extensions.Logging.ILogger<CatalogProductLookup>>(),
                new TryOn.Services.MagickImageTranscoder(services.GetRequiredService<Microsoft.Extensions.Logging.ILogger<TryOn.Services.MagickImageTranscoder>>()));
        var converted = 0;
        var brand = args.Option("brand");
        var max = Math.Clamp(int.TryParse(args.Option("max"), out var m) ? m : DefaultMax, 1, MaxProducts);

        var products = (await repository.GetAllAsync<CatalogProductEntity>(CatalogProductEntity.GetPk(), ct))
            .Where(p => !p.Retired && !CatalogRules.IsBeauty(p.Category) && (brand is null || p.BrandId == brand))
            .OrderBy(p => p.BrandId, StringComparer.Ordinal).ThenBy(p => p.Id, StringComparer.Ordinal)
            .Take(max)
            .ToList();

        var rows = new List<IReadOnlyList<string>>();
        var byReason = new Dictionary<string, int>(StringComparer.Ordinal);
        // One public product image URL per host + reason, to try the CDN by hand (catalog data, not user data).
        var samples = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var product in products)
        {
            var snapshot = await lookup.GetAsync(product.Id, ct);
            if (snapshot is null)
                continue;
            var (image, host, problem) = await lookup.TryReadImageAsync(snapshot, ct);
            if (image is not null && image.ContentType == "image/webp" && args.Flag("transcode") && !snapshot.ImageKey!.EndsWith(".webp", StringComparison.OrdinalIgnoreCase))
                converted++;
            if (image is null)
            {
                var reason = problem ?? "empty";
                byReason[reason] = byReason.GetValueOrDefault(reason) + 1;
                samples.TryAdd($"{host ?? "-"} · {reason}", snapshot.ImageKey ?? "-");
                rows.Add([product.BrandId, product.Id, host ?? "-", reason]);
            }
            await Task.Delay(150, ct); // polite to the brand CDNs
        }

        output.Line($"checked {products.Count} products{(brand is null ? "" : $" of {brand}")}: {rows.Count} without a usable image" +
            (args.Flag("transcode") ? $"; {converted} read as WebP (converted or served so)" : ""));
        if (rows.Count > 0)
            output.Table(["brand", "product", "host", "reason"], rows);
        foreach (var (key, url) in samples)
            output.Line($"sample {key}: {url}");
        output.Summary($"**catalog-image-check:** {products.Count} checked, {rows.Count} unusable" +
            (byReason.Count == 0 ? "" : " — " + string.Join(", ", byReason.OrderByDescending(r => r.Value).Select(r => $"{r.Key} × {r.Value}"))));
        return 0;
    }
}

/// <summary>
/// segment-check [--fix]: lists live content that shows a product outside its segment (request 2026-12-23, P0 "erkek look'unda
/// topuklu"): published editor posts and stories (FeedRules.SegmentMismatches, the publish guard) and looks shared to the feed
/// (LookSegmentCheck, the share guard). --fix (dev only) takes the offending products off the editor posts and stories, the
/// rest of the post stays; shared looks are only listed (they are the users' own). No AI call.
/// </summary>
internal static class SegmentCheckCommand
{
    public static async Task<int> RunAsync(IServiceProvider services, OpsArguments args, OpsOutput output, CancellationToken ct)
    {
        var fix = args.Flag("fix");
        if (fix && args.Stage != "dev")
        {
            output.Error("--fix is dev only");
            return 2;
        }
        await CheckAsync(services.GetRequiredService<IRepository>(),
            SegmentPolicy.Available(services.GetRequiredService<IOptionsMonitor<SegmentOptions>>().CurrentValue), fix, output, ct);
        return 0;
    }

    /// <summary>The scan (and with <paramref name="fix"/> the repair); returns how many items were mismatched and how many fixed.</summary>
    public static async Task<(int Mismatched, int Fixed)> CheckAsync(IRepository repository, IReadOnlyList<Segment> open, bool fix, OpsOutput output, CancellationToken ct)
    {

        var products = (await repository.GetAllAsync<CatalogProductEntity>(CatalogProductEntity.GetPk(), ct)).ToDictionary(p => p.Id, StringComparer.Ordinal);
        IEnumerable<CatalogProductEntity> Known(IEnumerable<string> ids) => ids.Where(products.ContainsKey).Select(id => products[id]);
        // "id (segment · category · bag type)": what made the product a mismatch.
        string Describe(IEnumerable<string> ids) => string.Join(", ", ids.Select(id => products.TryGetValue(id, out var p)
            ? $"{id} ({p.Segment.ToString().ToLowerInvariant()} · {p.Category.ToString().ToLowerInvariant()}{(p.Category == ProductCategory.Bag ? $" · {p.BagType ?? "untyped"}" : "")})"
            : id));

        var rows = new List<IReadOnlyList<string>>();
        var fixedCount = 0;
        foreach (var post in (await repository.GetAllAsync<FeedPostEntity>(FeedPostEntity.GetPk(), ct)).Where(p => p.Published && !p.Retired))
        {
            var mismatched = FeedRules.SegmentMismatches(post.Segment, Known(post.ProductIds), open);
            if (mismatched.Count == 0)
                continue;
            var state = "listed";
            if (fix)
            {
                post.ProductIds = post.ProductIds.Where(id => !mismatched.Contains(id)).ToList();
                post.UpdatedAt = DateTime.UtcNow;
                state = (await repository.TransactWriteAsync([TransactWriteOperation.PutExisting(post)], ct)).Applied ? "products removed" : "not written";
                fixedCount += state == "products removed" ? 1 : 0;
            }
            rows.Add(["post", post.Id, post.Title.GetValueOrDefault("tr") ?? post.Title.Values.FirstOrDefault() ?? "", post.Segment?.ToString() ?? "all", Describe(mismatched), state]);
        }

        foreach (var story in (await repository.GetAllAsync<FeedStoryEntity>(FeedStoryEntity.GetPk(), ct)).Where(s => s.Published && !s.Retired && s.ProductId is not null))
        {
            var mismatched = FeedRules.SegmentMismatches(story.Segment, Known([story.ProductId!]), open);
            if (mismatched.Count == 0)
                continue;
            var state = "listed";
            if (fix)
            {
                story.ProductId = null;
                story.UpdatedAt = DateTime.UtcNow;
                state = (await repository.TransactWriteAsync([TransactWriteOperation.PutExisting(story)], ct)).Applied ? "product removed" : "not written";
                fixedCount += state == "product removed" ? 1 : 0;
            }
            rows.Add(["story", story.Id, story.Headline.GetValueOrDefault("tr") ?? "", story.Segment?.ToString() ?? "all", Describe(mismatched), state]);
        }

        foreach (var shared in (await repository.GetAllAsync<FeedUserPostEntity>(FeedUserPostEntity.GetPk(), ct)).Where(p => p.RemovedAt is null))
        {
            var look = await repository.GetAsync<LookEntity>(LookEntity.GetPk(shared.OwnerTenantId), LookEntity.GetSk(shared.LookId), ct);
            var owner = await repository.GetAsync<TenantEntity>(TenantEntity.GetPk(), TenantEntity.GetSk(shared.OwnerTenantId), ct);
            if (look is null || owner is null)
                continue;
            var mismatched = await LookSegmentCheck.MismatchesAsync(repository, look, owner.Segment, ct);
            if (mismatched.Count > 0)
                rows.Add(["shared look", shared.Id, look.Name ?? "", SegmentPolicy.Of(owner.Segment).ToString(), Describe(mismatched), "listed (the user's own)"]);
        }

        output.Line($"{rows.Count} item(s) show a product outside their segment{(fix ? $"; fixed {fixedCount}" : "")}");
        if (rows.Count > 0)
            output.Table(["kind", "id", "title", "segment", "products", "state"], rows);
        output.Summary($"**segment-check:** {rows.Count} mismatched{(fix ? $", {fixedCount} fixed" : " (nothing written)")}");
        return (rows.Count, fixedCount);
    }
}
