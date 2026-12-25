using Domain.Entity;
using Domain.Enum;
using Domain.Manager;
using Domain.Services;
using Infrastructure.Services.Integration;
using Microsoft.Extensions.DependencyInjection;

namespace Ops.Commands;

/// <summary>
/// data-fix (dev only; owner decision 2026-12-25, request 2026-12-23 P0 follow-ups). Every part is optional, --dry-run lists:
///  --bag-type id=type[,id=type]   sets a catalog bag's type (e.g. communite-15024895=backpack, the men's look's untyped bag);
///  --retire-unreadable brand      retires the brand's products whose image answers 404 now (read again, never from a list);
///  --look name --remove-heels     ("_" for a space)   takes the heels (sub-type heels, or "topuklu"/"heel" in the name) off every look of that name
///                                 that is shared in Akış ("Navy and Beige" of @testaccount); the look and the post stay.
/// </summary>
internal static class DataFixCommand
{
    public static async Task<int> RunAsync(IServiceProvider services, OpsArguments args, OpsOutput output, CancellationToken ct)
    {
        var repository = services.GetRequiredService<IRepository>();
        var dryRun = args.DryRun;
        var changes = new List<IReadOnlyList<string>>();

        if (args.Option("bag-type") is { } bagTypes)
            foreach (var pair in bagTypes.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                var (id, type) = pair.Split('=', 2) is [var i, var t] ? (i.Trim(), t.Trim()) : (pair, "");
                changes.Add(["bag-type", id, await SetBagTypeAsync(repository, id, type, dryRun, ct)]);
            }

        if (args.Option("retire-unreadable") is { } brand)
        {
            var lookup = services.GetRequiredService<ICatalogProductLookup>() as CatalogProductLookup
                ?? throw new InvalidOperationException("the catalog product lookup is not the HTTP reader");
            foreach (var product in (await repository.GetAllAsync<CatalogProductEntity>(CatalogProductEntity.GetPk(), ct))
                         .Where(p => !p.Retired && p.BrandId == brand).OrderBy(p => p.Id, StringComparer.Ordinal))
            {
                var snapshot = await lookup.GetAsync(product.Id, ct);
                if (snapshot is null)
                    continue;
                var (image, _, problem) = await lookup.TryReadImageAsync(snapshot, ct);
                if (image is null && problem == "status_404")
                    changes.Add(["retire", product.Id, await RetireAsync(repository, product, dryRun, ct)]);
                await Task.Delay(150, ct);
            }
        }

        // "_" stands for a space: the ops workflow splits its arguments on whitespace (--look Navy_and_Beige).
        if (args.Option("look")?.Replace('_', ' ') is { } lookName && args.Flag("remove-heels"))
            foreach (var row in await RemoveHeelsAsync(repository, lookName, dryRun, ct))
                changes.Add(row);

        output.Line($"{changes.Count} change(s){(dryRun ? " (dry run, nothing written)" : "")}");
        if (changes.Count > 0)
            output.Table(["kind", "id", "result"], changes);
        output.Summary($"**data-fix:** {changes.Count} change(s){(dryRun ? " listed (dry run)" : "")}");
        return 0;
    }

    public static async Task<string> SetBagTypeAsync(IRepository repository, string id, string type, bool dryRun, CancellationToken ct)
    {
        var product = await repository.GetAsync<CatalogProductEntity>(CatalogProductEntity.GetPk(), CatalogProductEntity.GetSk(id), ct);
        if (product is null)
            return "not found";
        if (product.Category != ProductCategory.Bag)
            return $"not a bag ({product.Category})";
        if (string.IsNullOrWhiteSpace(type))
            return "no type given";
        var before = product.BagType ?? "untyped";
        if (!dryRun)
        {
            product.BagType = type.ToLowerInvariant();
            product.UpdatedAt = DateTime.UtcNow;
            await repository.SaveAsync(product, ct);
        }
        return $"{before} → {type.ToLowerInvariant()}";
    }

    public static async Task<string> RetireAsync(IRepository repository, CatalogProductEntity product, bool dryRun, CancellationToken ct)
    {
        if (!dryRun)
        {
            product.Retired = true;
            product.UpdatedAt = DateTime.UtcNow;
            await repository.SaveAsync(product, ct);
        }
        return "image 404 → retired";
    }

    public static bool IsHeel(ItemEntity item) =>
        item.Category == ItemCategory.Shoes
        && (string.Equals(item.Subcategory, "heels", StringComparison.OrdinalIgnoreCase)
            || item.Name is { } name && (name.Contains("topuklu", StringComparison.OrdinalIgnoreCase) || name.Contains("heel", StringComparison.OrdinalIgnoreCase)));

    /// <summary>Shared looks (Akış) named <paramref name="lookName"/>: their heel slots removed; one row per look.</summary>
    public static async Task<List<IReadOnlyList<string>>> RemoveHeelsAsync(IRepository repository, string lookName, bool dryRun, CancellationToken ct)
    {
        var rows = new List<IReadOnlyList<string>>();
        foreach (var shared in (await repository.GetAllAsync<FeedUserPostEntity>(FeedUserPostEntity.GetPk(), ct)).Where(p => p.RemovedAt is null))
        {
            var look = await repository.GetAsync<LookEntity>(LookEntity.GetPk(shared.OwnerTenantId), LookEntity.GetSk(shared.LookId), ct);
            if (look is null || !string.Equals(look.Name?.Trim(), lookName.Trim(), StringComparison.OrdinalIgnoreCase))
                continue;
            var heels = new List<string>();
            foreach (var slot in look.Slots.Where(s => s.ItemId is not null))
            {
                var item = await repository.GetAsync<ItemEntity>(ItemEntity.GetPk(look.TenantId), ItemEntity.GetSk(slot.ItemId!), ct);
                if (item is not null && IsHeel(item))
                    heels.Add(slot.ItemId!);
            }
            var pieces = string.Join(", ", look.Slots.Select(s => $"{s.Slot}:{s.ItemId ?? s.ProductId}"));
            if (heels.Count == 0)
            {
                rows.Add(["look", look.Id, $"no heels among {pieces}"]);
                continue;
            }
            if (!dryRun)
            {
                look.Slots = [.. look.Slots.Where(s => s.ItemId is null || !heels.Contains(s.ItemId))];
                look.UpdatedAt = DateTime.UtcNow;
                // Versioned like any look write, so the owner's devices pick the change up on their next sync.
                if (!await repository.SaveIfVersionAsync(look, look.Version, ct))
                {
                    rows.Add(["look", look.Id, "changed meanwhile, not written (run again)"]);
                    continue;
                }
            }
            rows.Add(["look", look.Id, $"removed {string.Join(", ", heels)} (was {pieces})"]);
        }
        if (rows.Count == 0)
            rows.Add(["look", lookName, "no shared look of that name"]);
        return rows;
    }
}
