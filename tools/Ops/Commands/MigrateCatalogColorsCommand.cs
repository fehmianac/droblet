using Domain.Entity;
using Domain.Manager;
using Domain.Services;
using Microsoft.Extensions.DependencyInjection;
using Ops.Commands.BrandImport;

namespace Ops.Commands;

/// <summary>
/// migrate-catalog-colors [--dry-run]: request 2026-12-23 §3.2 — a catalog colour is one of the app palette's ids, so the
/// wardrobe takes it over as it is. Products saved before that keep free text ("Lacivert", "navy blue", "SİYAH/BEYAZ"): each
/// unknown name is mapped with the brand import's colour dictionary (SourceColors), known ids stay, order kept, at most
/// three; a name nothing matches becomes "other". Only the colours are written. Idempotent; no AI; allowed on prod.
/// </summary>
internal static class MigrateCatalogColorsCommand
{
    public static async Task<int> RunAsync(IServiceProvider services, OpsArguments args, OpsOutput output, CancellationToken ct)
    {
        var (changed, _) = await MigrateAsync(services.GetRequiredService<IRepository>(), args.Flag("dry-run"), output, ct);
        if (!args.Flag("dry-run") && changed > 0)
            services.GetRequiredService<ICatalogService>().InvalidateCache();
        return 0;
    }

    /// <summary>The palette ids of one product's colours (unchanged when every one is already an id).</summary>
    public static IReadOnlyList<string> Migrate(IReadOnlyList<string> colors)
    {
        var result = new List<string>();
        foreach (var color in colors)
        {
            var folded = color.Trim().ToLowerInvariant();
            IReadOnlyList<string> ids = ColorCatalog.IsKnown(folded) ? [folded] : SourceColors.Normalize([color]);
            foreach (var id in ids)
                if (!result.Contains(id) && result.Count < SourceColors.MaxColors)
                    result.Add(id);
        }
        // "other" next to a real colour says nothing.
        if (result.Count > 1)
            result.Remove(ColorCatalog.OtherId);
        return result;
    }

    public static async Task<(int Changed, int Total)> MigrateAsync(IRepository repository, bool dryRun, OpsOutput output, CancellationToken ct)
    {
        var products = await repository.GetAllAsync<CatalogProductEntity>(CatalogProductEntity.GetPk(), ct);
        var rows = new List<IReadOnlyList<string>>();
        foreach (var product in products.OrderBy(p => p.Id, StringComparer.Ordinal))
        {
            if (product.Colors.Count == 0 || product.Colors.All(c => ColorCatalog.IsKnown(c)))
                continue;
            var next = Migrate(product.Colors);
            rows.Add([product.BrandId, product.Id, string.Join(", ", product.Colors), string.Join(", ", next), dryRun ? "would be written" : "written"]);
            if (dryRun)
                continue;
            product.Colors = [.. next];
            await repository.SaveAsync(product, ct);
        }
        output.Line($"{rows.Count} of {products.Count} products had colours outside the palette{(dryRun ? " (dry run, nothing written)" : "")}");
        if (rows.Count > 0)
            output.Table(["brand", "product", "was", "now", "state"], rows);
        output.Summary($"**migrate-catalog-colors:** {rows.Count} of {products.Count} products{(dryRun ? " would change" : " changed")}");
        return (rows.Count, products.Count);
    }
}
