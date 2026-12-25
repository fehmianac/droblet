using Domain.Entity;
using Domain.Enum;
using Domain.Services;
using Domain.Services.Ai;

namespace DomainTests.Services;

/// <summary>"Bu kombinle şunu dene" and the beauty reminders (request §4.4): rule based, no AI.</summary>
public class BeautyTipsTests
{
    private static readonly DateTime Created = new(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);

    private static BeautyCandidate Shade(string id, BeautyTipKind kind, string color, BeautyTipSource source = BeautyTipSource.Bag, int ageDays = 0) =>
        new(id, source, kind, color, null, Created.AddDays(-ageDays));

    private static BeautyCandidate Perfume(string id, FragranceWeight? weight, BeautyTipSource source = BeautyTipSource.Bag) =>
        new(id, source, BeautyTipKind.Perfume, null, weight, Created);

    [Fact]
    public void ToneOnTone_BeatsAContrast_AndNamesThePieceColour()
    {
        var picks = BeautyTips.Pick(["burgundy", "white"], Occasion.Weekend, Season.Spring,
            [Shade("terracotta", BeautyTipKind.Lipstick, "terracotta"), Shade("red", BeautyTipKind.Lipstick, "red")]);

        var lip = Assert.Single(picks);
        Assert.Equal(("red", BeautyTipReason.ToneOnTone, "burgundy"), (lip.Candidate.Id, lip.Reason, lip.LookColorId));
    }

    [Fact]
    public void Contrast_WithNavy_IsSuggested_AClashingShadeNever()
    {
        var navy = BeautyTips.Score(Shade("coral", BeautyTipKind.Lipstick, "coral"), ["navy", "cobalt"], Occasion.Weekend, Season.Winter)!;
        Assert.Equal((BeautyTipReason.Contrast, "navy"), (navy.Reason, navy.LookColorId));
        Assert.True(navy.Score >= BeautyTips.MinShadeScore);

        // Red lips with a pink or orange piece fight: never suggested.
        Assert.Null(BeautyTips.Score(Shade("red", BeautyTipKind.Lipstick, "red"), ["pink", "black"], Occasion.Dinner, Season.Winter));
        Assert.Null(BeautyTips.Score(Shade("fuchsia", BeautyTipKind.NailPolish, "fuchsia"), ["orange"], null, Season.Summer));
    }

    [Fact]
    public void NeutralLook_TakesAStatementShade_APrintAQuietNude()
    {
        var neutral = BeautyTips.Pick(["black", "white", "camel"], Occasion.Dinner, Season.Winter,
            [Shade("nude", BeautyTipKind.Lipstick, "beige"), Shade("red", BeautyTipKind.Lipstick, "red")]);
        Assert.Equal("red", Assert.Single(neutral).Candidate.Id);
        Assert.Equal(BeautyTipReason.NeutralLook, neutral[0].Reason);

        var print = BeautyTips.Pick([ColorCatalog.MulticolorId], Occasion.Weekend, Season.Summer,
            [Shade("nude", BeautyTipKind.Lipstick, "blush"), Shade("red", BeautyTipKind.Lipstick, "red")]);
        Assert.Equal(("nude", BeautyTipReason.QuietPrint), (Assert.Single(print).Candidate.Id, print[0].Reason));
    }

    [Fact]
    public void Office_PrefersASoftShade_ALookWithoutKnownColoursGetsNone()
    {
        var office = BeautyTips.Pick(["grey", "white"], Occasion.Office, Season.Spring,
            [Shade("peach", BeautyTipKind.NailPolish, "peach"), Shade("purple", BeautyTipKind.NailPolish, "purple")]);
        Assert.Equal("peach", Assert.Single(office).Candidate.Id);

        Assert.Empty(BeautyTips.Pick([ColorCatalog.OtherId], Occasion.Office, Season.Spring, [Shade("peach", BeautyTipKind.NailPolish, "peach")]));
        Assert.Empty(BeautyTips.Pick([], null, Season.Spring, [Shade("peach", BeautyTipKind.NailPolish, "peach")]));
    }

    [Fact]
    public void TheBagComesFirst_TheCatalogOnlyWhenNothingOwnedFits()
    {
        // The catalog shade would score higher (tone on tone), but the bag's fits: the bag wins.
        var bagFirst = BeautyTips.Pick(["navy"], Occasion.Weekend, Season.Winter,
            [Shade("bag-coral", BeautyTipKind.Lipstick, "coral"), Shade("cat-blue", BeautyTipKind.Lipstick, "cobalt", BeautyTipSource.Catalog)]);
        Assert.Equal(BeautyTipSource.Bag, Assert.Single(bagFirst).Candidate.Source);

        // The bag's only lipstick clashes: the catalog's comes.
        var fallback = BeautyTips.Pick(["pink"], Occasion.Weekend, Season.Winter,
            [Shade("bag-red", BeautyTipKind.Lipstick, "red"), Shade("cat-pink", BeautyTipKind.Lipstick, "fuchsia", BeautyTipSource.Catalog)]);
        Assert.Equal("cat-pink", Assert.Single(fallback).Candidate.Id);
    }

    [Theory]
    [InlineData(Occasion.Office, Season.Winter, FragranceWeight.Light)]
    [InlineData(Occasion.Sport, Season.Winter, FragranceWeight.Light)]
    [InlineData(Occasion.Travel, Season.Winter, FragranceWeight.Light)]
    [InlineData(Occasion.Dinner, Season.Summer, FragranceWeight.Rich)]
    [InlineData(Occasion.Wedding, Season.Summer, FragranceWeight.Rich)]
    [InlineData(Occasion.Weekend, Season.Summer, FragranceWeight.Light)]
    [InlineData(Occasion.Weekend, Season.Winter, FragranceWeight.Rich)]
    [InlineData(null, Season.Autumn, FragranceWeight.Rich)]
    public void Perfume_ByOccasionAndSeason(Occasion? occasion, Season season, FragranceWeight wanted) =>
        Assert.Equal(wanted, BeautyTips.WantedWeight(occasion, season));

    [Fact]
    public void Perfume_TheRightWeight_ABagPerfumeOfUnknownWeightAsSignature_NeverAWrongOne()
    {
        var office = BeautyTips.Pick(["navy"], Occasion.Office, Season.Winter, [Perfume("rich", FragranceWeight.Rich), Perfume("light", FragranceWeight.Light)]);
        Assert.Equal(("light", BeautyTipReason.Fresh), (Assert.Single(office).Candidate.Id, office[0].Reason));

        var unknown = BeautyTips.Pick([], Occasion.Dinner, Season.Winter, [Perfume("mine", null), Perfume("shop", null, BeautyTipSource.Catalog)]);
        Assert.Equal(("mine", BeautyTipReason.Signature), (Assert.Single(unknown).Candidate.Id, unknown[0].Reason));

        Assert.Empty(BeautyTips.Pick([], Occasion.Dinner, Season.Winter, [Perfume("light", FragranceWeight.Light, BeautyTipSource.Catalog)]));
    }

    [Theory]
    [InlineData(ProductCategory.Makeup, "Matte Ruj", null, "lipstick")]
    [InlineData(ProductCategory.Makeup, "Lip Gloss", null, "lip-gloss")]
    [InlineData(ProductCategory.Makeup, "Kalıcı Oje", null, "nail-polish")]
    [InlineData(ProductCategory.Makeup, "Nail Lacquer", null, "nail-polish")]
    [InlineData(ProductCategory.Makeup, "Maskara", null, null)]
    [InlineData(ProductCategory.Makeup, "Velvet", "lipstick", "lipstick")]
    [InlineData(ProductCategory.Fragrance, "Erkek Parfüm EDT 100 ml", null, "edt")]
    [InlineData(ProductCategory.Fragrance, "Kadın Parfüm Eau de Parfum", null, "edp")]
    [InlineData(ProductCategory.Fragrance, "Kadın Parfüm", null, null)]
    public void CatalogSubtype_ThePanelsElseTheName(ProductCategory category, string name, string? stored, string? expected)
    {
        var product = new CatalogProductEntity { Id = "p", BrandId = "b", Category = category, Name = new() { ["tr"] = name }, BeautySubtype = stored };
        Assert.Equal(expected, BeautyTips.SubtypeOf(product));
    }

    [Fact]
    public void Weight_FromTheConcentration()
    {
        Assert.Equal(FragranceWeight.Light, BeautyTips.WeightOf("cologne", []));
        Assert.Equal(FragranceWeight.Rich, BeautyTips.WeightOf(null, ["Black Opium Eau de Parfum"]));
        Assert.Equal(FragranceWeight.Light, BeautyTips.WeightOf(null, ["Wood Sage Cologne"]));
        Assert.Null(BeautyTips.WeightOf(null, ["Wood Sage & Sea Salt"]));
        Assert.Equal(BeautyTipKind.NailPolish, BeautyTips.KindOf(BeautyType.Makeup, "nail-polish"));
        Assert.Null(BeautyTips.KindOf(BeautyType.Makeup, "mascara"));
        Assert.Equal(BeautyTipKind.Perfume, BeautyTips.KindOf(BeautyType.Fragrance, null));
    }

    [Fact]
    public void ShadeHex_MapsToTheNearestPaletteColour()
    {
        Assert.Equal("red", BeautyTips.ColorOfHex("#C8102E"));
        Assert.Null(BeautyTips.ColorOfHex(null));
        Assert.Null(BeautyTips.ColorOfHex("red"));
    }

    [Fact]
    public void Refill_SameBrandAndName_SameShadeFirst_LiveAndSegmentOnly()
    {
        var item = new BeautyItemEntity { Id = "b1", TenantId = "t", Type = BeautyType.Makeup, Brand = "MAC", Name = "Matte Lipstick", ShadeName = "Velvet Teddy" };
        var brands = new Dictionary<string, string> { ["mac"] = "M·A·C", ["other"] = "Other" };
        brands["mac"] = "MAC";
        CatalogProductEntity P(string id, string brand = "mac", string name = "Matte Lipstick", string? shade = null, bool retired = false, CatalogSegment segment = CatalogSegment.Women,
            ProductCategory category = ProductCategory.Makeup) =>
            new() { Id = id, BrandId = brand, Name = new() { ["tr"] = name }, Shade = shade, Retired = retired, Segment = segment, Category = category, CreatedAt = Created };

        var catalog = new[]
        {
            P("other-shade", shade: "Ruby Woo"),
            P("same-shade", shade: "velvet teddy"),
            P("other-brand", brand: "other"),
            P("retired", shade: "Velvet Teddy", retired: true),
            P("skincare", category: ProductCategory.Skincare),
        };
        Assert.Equal("same-shade", BeautyTips.Refill(item, catalog, brands, Segment.Women)!.Id);
        Assert.Null(BeautyTips.Refill(item, catalog.Select(p => { p.Segment = CatalogSegment.Women; return p; }), brands, Segment.Men));
        Assert.Null(BeautyTips.Refill(new BeautyItemEntity { Id = "x", TenantId = "t", Type = BeautyType.Makeup, Name = "Matte Lipstick" }, catalog, brands, Segment.Women));
    }
}

public class BeautyLifetimeTests
{
    [Theory]
    [InlineData(BeautyType.Makeup, "mascara", 3)]
    [InlineData(BeautyType.Makeup, "lipstick", 12)]
    [InlineData(BeautyType.Makeup, "eyeshadow", 24)]
    [InlineData(BeautyType.Skincare, null, 6)]
    [InlineData(BeautyType.Fragrance, "edp", 36)]
    [InlineData(BeautyType.Haircare, null, 12)]
    public void Defaults_ByType(BeautyType type, string? subtype, int months) => Assert.Equal(months, BeautyLifetime.DefaultMonths(type, subtype));

    [Fact]
    public void Reminder_TwoWeeksBefore_AWeekForShortLives_TodayWhenLate_NoneOnceOut()
    {
        var today = new DateOnly(2026, 12, 25);
        Assert.Equal(new DateOnly(2027, 1, 12).AddDays(-14), BeautyLifetime.RemindOn(new DateOnly(2026, 1, 12), 12, today));
        Assert.Equal(new DateOnly(2027, 3, 1).AddDays(-7), BeautyLifetime.RemindOn(new DateOnly(2026, 12, 1), 3, today));
        Assert.Equal(today, BeautyLifetime.RemindOn(new DateOnly(2026, 1, 1), 12, today));
        Assert.Null(BeautyLifetime.RemindOn(new DateOnly(2025, 1, 1), 12, today));
    }

    [Fact]
    public void OpenedOn_ARealPastDay()
    {
        var today = new DateOnly(2026, 12, 25);
        Assert.True(BeautyLifetime.IsValidOpenedOn("2026-01-12", today));
        Assert.True(BeautyLifetime.IsValidOpenedOn("2026-12-26", today));   // a day of slack for time zones
        Assert.False(BeautyLifetime.IsValidOpenedOn("2027-01-12", today));
        Assert.False(BeautyLifetime.IsValidOpenedOn("12.01.2026", today));
        Assert.False(BeautyLifetime.IsValidOpenedOn("1999-12-31", today));
    }
}
