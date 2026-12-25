using Domain.Entity;
using Domain.Enum;
using Domain.Services;

namespace DomainTests;

/// <summary>Çocuk dolabı rules (docs/api/kids.md): what is shared, what is an outfit piece, shelves with missing series pieces.</summary>
public class KidsCatalogTests
{
    private static KidItemEntity Item(string id, KidCategory category, string? name = null, string? brand = null, string? series = null, string? productId = null) => new()
    {
        Id = id, TenantId = "t", ChildId = "c", Saved = true, Category = category, Name = name ?? id, Brand = brand, Series = series, CatalogProductId = productId,
        CreatedAt = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc),
    };

    private static CatalogProductEntity Product(string id, ProductCategory category, string name, string brandId = "popmart", string? series = null, int? ageMin = null) => new()
    {
        Id = id, BrandId = brandId, Category = category, Name = new() { ["tr"] = name }, Series = series, AgeMin = ageMin,
        CreatedAt = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc),
    };

    [Fact]
    public void Categories_SharingAndOutfitRules()
    {
        Assert.True(KidsCatalog.IsShareable(KidCategory.Plush) && KidsCatalog.IsShareable(KidCategory.Figure) && KidsCatalog.IsShareable(KidCategory.Bag) && KidsCatalog.IsShareable(KidCategory.HairAccessory));
        Assert.False(KidsCatalog.IsShareable(KidCategory.Clothing) || KidsCatalog.IsShareable(KidCategory.Cosmetics));
        Assert.False(KidsCatalog.IsOutfitPiece(KidCategory.Plush) || KidsCatalog.IsOutfitPiece(KidCategory.Figure) || KidsCatalog.IsOutfitPiece(KidCategory.Cosmetics));
        Assert.True(KidsCatalog.IsOutfitPiece(KidCategory.Bag) && KidsCatalog.IsOutfitPiece(KidCategory.HairAccessory));
        foreach (var category in System.Enum.GetValues<KidCategory>())
            Assert.Equal(category, KidsCatalog.FromProduct(KidsCatalog.ToProduct(category)));
        Assert.All(System.Enum.GetValues<KidCategory>(), c => Assert.True(CatalogRules.IsKids(KidsCatalog.ToProduct(c))));
        Assert.True(KidsCatalog.IsPin("0420"));
        Assert.False(KidsCatalog.IsPin("12a4") || KidsCatalog.IsPin("12345"));
    }

    [Fact]
    public void KidsProducts_NeverInTheAdultStore_OrAnAdultSegmentList()
    {
        var plush = Product("p1", ProductCategory.Plush, "Bunny");
        Assert.False(CatalogRules.Matches(plush, new CatalogQuery()));
        Assert.True(CatalogRules.Matches(plush, new CatalogQuery(Category: ProductCategory.Plush)));
        Assert.Empty(CatalogRules.ForSegment([plush], Segment.Women));
        // Kids cosmetics only with the maker's age.
        Assert.False(KidsCatalog.IsListable(Product("c1", ProductCategory.KidsCosmetics, "Balm")));
        Assert.True(KidsCatalog.IsListable(Product("c2", ProductCategory.KidsCosmetics, "Balm", ageMin: 3)));
    }

    [Fact]
    public void Shelves_GroupByBrandAndSeries_AndMarkTheMissingPiecesOfASeries()
    {
        var items = new[]
        {
            Item("a", KidCategory.Figure, "Zimomo", "Pop Mart", "The Monsters", productId: "z"),
            Item("b", KidCategory.Figure, "tycoco", "Pop Mart", "the monsters"),   // same series, owned by name
            Item("c", KidCategory.Plush, "Bashful Bunny", "Jellycat"),
            Item("d", KidCategory.Clothing, "Tişört"),
        };
        var catalog = new[]
        {
            Product("z", ProductCategory.Figure, "Zimomo", series: "The Monsters"),
            Product("t", ProductCategory.Figure, "Tycoco", series: "The Monsters"),
            Product("s", ProductCategory.Figure, "Spooky", series: "The Monsters"),
            Product("o", ProductCategory.Figure, "Other", series: "Skullpanda"),
        };
        var shelves = KidsCatalog.Shelves(items, catalog, new Dictionary<string, string> { ["popmart"] = "Pop Mart" }, "tr");

        Assert.Equal(2, shelves.Count);
        var series = Assert.Single(shelves, s => s.Series is not null);
        Assert.Equal(2, series.Owned.Count);
        Assert.Equal(["s"], series.Missing.Select(p => p.Id));
        var jellycat = Assert.Single(shelves, s => s.Series is null);
        Assert.Equal(("Jellycat", 1, 0), (jellycat.Brand, jellycat.Owned.Count, jellycat.Missing.Count));
    }

    [Fact]
    public void Outfit_ReportsTheMissingSlots_WithNoClothing()
    {
        var outfit = KidsCatalog.Outfit([Item("p", KidCategory.Plush), Item("h", KidCategory.HairAccessory)], KidOccasion.Daily, 1);
        Assert.Equal(["h"], outfit.Pieces.Select(p => p.Id));
        Assert.Equal(["top", "bottom", "shoes"], outfit.MissingSlots);
    }
}
