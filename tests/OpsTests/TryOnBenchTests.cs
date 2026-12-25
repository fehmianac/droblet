using Domain.Entity;
using Domain.Enum;
using Ops;
using Ops.Commands;

namespace OpsTests;

/// <summary>tryon-bench picks the P0 checklist per segment; dev only, the AI-call cap bounded. No AWS, no AI.</summary>
public class TryOnBenchTests
{
    private static CatalogProductEntity P(string id, ProductCategory category, CatalogSegment segment, string brand = "b") =>
        new() { Id = id, BrandId = brand, Category = category, Segment = segment, Images = ["https://img.example/x.jpg"] };

    [Fact]
    public void Picks_TheChecklistOfTheSegment_UnisexIncluded()
    {
        var all = new[]
        {
            P("a-tee", ProductCategory.Tshirt, CatalogSegment.Men), P("b-shirt", ProductCategory.Shirt, CatalogSegment.Unisex),
            P("c-trousers", ProductCategory.Trousers, CatalogSegment.Men), P("d-jeans", ProductCategory.Jeans, CatalogSegment.Men),
            P("e-shorts", ProductCategory.Shorts, CatalogSegment.Men), P("f-jacket", ProductCategory.Jacket, CatalogSegment.Men),
            P("g-shoes", ProductCategory.Shoes, CatalogSegment.Men), P("h-lulu", ProductCategory.Activewear, CatalogSegment.Men, "lululemon"),
            P("i-dress", ProductCategory.Dress, CatalogSegment.Women),
        };

        var picks = TryOnBenchCommand.Pick(all, CatalogSegment.Men);

        Assert.Equal(["a-tee", "c-trousers", "e-shorts", "f-jacket", "h-lulu"], picks.Singles.Select(s => s.Product.Id));
        Assert.Equal(["b-shirt", "d-jeans"], picks.Outfits[0].Pieces.Select(p => p.Id));
        Assert.Equal(["a-tee", "c-trousers", "f-jacket", "g-shoes"], picks.Outfits[1].Pieces.Select(p => p.Id));
        Assert.DoesNotContain(picks.Singles, s => s.Product.Id == "i-dress");
    }

    [Fact]
    public void IsDevOnly()
    {
        Assert.NotNull(OpsArguments.Parse(["tryon-bench", "--stage", "prod"]).Error);
        Assert.Null(OpsArguments.Parse(["tryon-bench", "--stage", "dev", "--max-calls", "28", "--burst", "4", "--label", "sunburst"]).Error);
    }
}
