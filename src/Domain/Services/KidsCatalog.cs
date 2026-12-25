using Domain.Entity;
using Domain.Enum;

namespace Domain.Services;

/// <summary>
/// Çocuk dolabı rules (request 2026-12-23 §1, docs/api/kids.md): categories and sub-types, what may be shown to friends, what
/// may be an outfit piece, the catalog mapping, the collection shelves and the rule-based outfit (no AI).
/// </summary>
public static class KidsCatalog
{
    public const int MaxName = 80;
    public const int MaxBrand = 60;
    public const int MaxSeries = 80;
    public const int MaxChildName = 30;
    public const int MaxColors = 4;

    /// <summary>Illustrated avatars of a child profile (never a photo).</summary>
    public static readonly IReadOnlyList<string> Avatars = ["bear", "bunny", "fox", "whale", "star", "cloud"];

    public static readonly IReadOnlyDictionary<KidCategory, IReadOnlyList<string>> Subtypes = new Dictionary<KidCategory, IReadOnlyList<string>>
    {
        [KidCategory.Clothing] = ["top", "bottom", "dress", "outerwear"],
        [KidCategory.Bag] = ["backpack", "shoulder-bag", "bag-charm"],
        [KidCategory.HairAccessory] = ["clip", "tiara", "headband"],
    };

    public static IReadOnlyList<string> SubtypeIds { get; } = Subtypes.Values.SelectMany(v => v).Distinct().ToList();

    /// <summary>The parent PIN: exactly four digits.</summary>
    public static bool IsPin(string? pin) => pin is { Length: 4 } && pin.All(char.IsAsciiDigit);

    public static bool IsSubtype(KidCategory? category, string? subtype) =>
        subtype is null || (category is { } c && Subtypes.TryGetValue(c, out var ids) && ids.Contains(subtype));

    /// <summary>Plush and figures: Koleksiyonum.</summary>
    public static bool IsCollection(KidCategory? category) => category is KidCategory.Plush or KidCategory.Figure;

    /// <summary>What a child may show to approved friends: the collection, bags and hair accessories (§1.2). Clothing stays private.</summary>
    public static bool IsShareable(KidCategory? category) => category is KidCategory.Plush or KidCategory.Figure or KidCategory.Bag or KidCategory.HairAccessory;

    /// <summary>Toys, figures and cosmetics never enter an outfit; clothing, shoes, bags and hair accessories may (§1.1).</summary>
    public static bool IsOutfitPiece(KidCategory? category) => category is KidCategory.Clothing or KidCategory.Shoes or KidCategory.Bag or KidCategory.HairAccessory;

    /// <summary>Occasions apply to clothing and shoes.</summary>
    public static bool TakesOccasion(KidCategory? category) => category is KidCategory.Clothing or KidCategory.Shoes;

    public static KidCategory? FromProduct(ProductCategory category) => category switch
    {
        ProductCategory.KidsClothing => KidCategory.Clothing,
        ProductCategory.KidsShoes => KidCategory.Shoes,
        ProductCategory.Plush => KidCategory.Plush,
        ProductCategory.Figure => KidCategory.Figure,
        ProductCategory.KidsBag => KidCategory.Bag,
        ProductCategory.HairAccessory => KidCategory.HairAccessory,
        ProductCategory.KidsCosmetics => KidCategory.Cosmetics,
        _ => null,
    };

    public static ProductCategory ToProduct(KidCategory category) => category switch
    {
        KidCategory.Clothing => ProductCategory.KidsClothing,
        KidCategory.Shoes => ProductCategory.KidsShoes,
        KidCategory.Plush => ProductCategory.Plush,
        KidCategory.Figure => ProductCategory.Figure,
        KidCategory.Bag => ProductCategory.KidsBag,
        KidCategory.HairAccessory => ProductCategory.HairAccessory,
        _ => ProductCategory.KidsCosmetics,
    };

    /// <summary>
    /// A catalog product a child profile may see: a live kids product; kids cosmetics only with the maker's age (request §10:
    /// only products the maker offers for children and that carry an age).
    /// </summary>
    public static bool IsListable(CatalogProductEntity product) =>
        !product.Retired && CatalogRules.IsKids(product.Category) && (product.Category != ProductCategory.KidsCosmetics || product.AgeMin is not null);

    /// <summary>Age reached this calendar year (by birth year: the profile stores no month or day).</summary>
    public static int AgeOf(int birthYear, DateOnly today) => today.Year - birthYear;

    public static string Normalize(string? value) => CatalogRules.NormalizeText(value);

    /// <summary>Shelf key: brand + series (normalized); a brand without series is one shelf ("Jellycat rafım").</summary>
    public static string ShelfKey(string? brand, string? series) => $"{Normalize(brand)}|{Normalize(series)}";

    /// <summary>
    /// Koleksiyonum: the saved plush and figures grouped by brand and series. A series shelf lists the series' live catalog
    /// products the child does not own as missing (owned = added from that product, or the same name). No value, no price.
    /// </summary>
    public static IReadOnlyList<KidShelf> Shelves(IEnumerable<KidItemEntity> items, IEnumerable<CatalogProductEntity> catalog,
        IReadOnlyDictionary<string, string> brandNames, string? language)
    {
        var collection = items.Where(i => i.Saved && IsCollection(i.Category)).ToList();
        var products = catalog.Where(p => IsListable(p) && p.Category is ProductCategory.Plush or ProductCategory.Figure && !string.IsNullOrWhiteSpace(p.Series)).ToList();
        string BrandOf(CatalogProductEntity p) => brandNames.TryGetValue(p.BrandId, out var n) ? n : p.BrandId;

        var shelves = new List<KidShelf>();
        foreach (var group in collection.GroupBy(i => ShelfKey(i.Brand, i.Series)).OrderBy(g => g.Key, StringComparer.Ordinal))
        {
            var owned = group.OrderBy(i => i.CreatedAt).ThenBy(i => i.Id, StringComparer.Ordinal).ToList();
            var first = owned[0];
            var series = owned.Select(i => i.Series).FirstOrDefault(s => !string.IsNullOrWhiteSpace(s));
            var brand = owned.Select(i => i.Brand).FirstOrDefault(b => !string.IsNullOrWhiteSpace(b));
            var missing = new List<CatalogProductEntity>();
            if (series is not null)
            {
                var ownedProducts = owned.Select(i => i.CatalogProductId).Where(id => id is not null).ToHashSet(StringComparer.Ordinal);
                var ownedNames = owned.Select(i => Normalize(i.Name)).Where(n => n.Length > 0).ToHashSet(StringComparer.Ordinal);
                missing = products
                    .Where(p => ShelfKey(BrandOf(p), p.Series) == group.Key)
                    .Where(p => !ownedProducts.Contains(p.Id) && !p.Name.Values.Any(n => ownedNames.Contains(Normalize(n))))
                    .OrderBy(p => p.CreatedAt).ThenBy(p => p.Id, StringComparer.Ordinal)
                    .ToList();
            }
            shelves.Add(new KidShelf(group.Key, brand, series, first.Category ?? KidCategory.Plush, owned, missing));
        }
        return shelves;
    }

    /// <summary>
    /// Kombinim: a rule-based outfit for an occasion — a dress, or a top and a bottom; shoes; then a bag and a hair accessory
    /// when the closet has them. Only clothing, shoes, bags and hair accessories (never toys, figures or cosmetics). Clothing
    /// and shoes without an occasion count as everyday. <paramref name="seed"/> picks a different combination ("Başka kombin").
    /// </summary>
    public static KidOutfit Outfit(IEnumerable<KidItemEntity> items, KidOccasion occasion, int seed)
    {
        var pieces = items.Where(i => i.Saved && IsOutfitPiece(i.Category)).OrderBy(i => i.Id, StringComparer.Ordinal).ToList();
        bool Fits(KidItemEntity i) => !TakesOccasion(i.Category) || i.Occasions.Contains(occasion) || (i.Occasions.Count == 0 && occasion == KidOccasion.Daily);
        var random = new Random(seed);
        KidItemEntity? Pick(IEnumerable<KidItemEntity> candidates)
        {
            var list = candidates.ToList();
            return list.Count == 0 ? null : list[random.Next(list.Count)];
        }

        var clothing = pieces.Where(i => i.Category == KidCategory.Clothing && Fits(i)).ToList();
        var dresses = clothing.Where(i => i.Subtype == "dress").ToList();
        var tops = clothing.Where(i => i.Subtype is "top" or null).ToList();
        var bottoms = clothing.Where(i => i.Subtype == "bottom").ToList();

        var chosen = new List<KidItemEntity>();
        var missing = new List<string>();
        var canPair = tops.Count > 0 && bottoms.Count > 0;
        if (dresses.Count > 0 && (!canPair || random.Next(2) == 0))
            chosen.Add(Pick(dresses)!);
        else
        {
            if (Pick(tops) is { } top) chosen.Add(top); else missing.Add("top");
            if (Pick(bottoms) is { } bottom) chosen.Add(bottom); else missing.Add("bottom");
        }
        if (Pick(clothing.Where(i => i.Subtype == "outerwear")) is { } outer && random.Next(2) == 0)
            chosen.Add(outer);
        if (Pick(pieces.Where(i => i.Category == KidCategory.Shoes && Fits(i))) is { } shoes) chosen.Add(shoes); else missing.Add("shoes");
        if (Pick(pieces.Where(i => i.Category == KidCategory.Bag && i.Subtype != "bag-charm")) is { } bag) chosen.Add(bag);
        if (Pick(pieces.Where(i => i.Category == KidCategory.HairAccessory)) is { } hair) chosen.Add(hair);
        return new KidOutfit(occasion, chosen, missing);
    }
}

public sealed record KidShelf(string Key, string? Brand, string? Series, KidCategory Category, IReadOnlyList<KidItemEntity> Owned, IReadOnlyList<CatalogProductEntity> Missing);

public sealed record KidOutfit(KidOccasion Occasion, IReadOnlyList<KidItemEntity> Pieces, IReadOnlyList<string> MissingSlots);
