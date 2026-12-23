using Domain.Entity;
using Domain.Enum;
using Domain.Extensions;
using Domain.Options;
using Domain.Services;
using Tests.Shared;

namespace DomainTests.Services;

public class HandleRulesTests
{
    [Theory]
    [InlineData("@Ayse.Style", "ayse.style")]
    [InlineData("  zeynep_01 ", "zeynep_01")]
    public void Normalize_StripsAtTrimsLowercases(string input, string expected) =>
        Assert.Equal(expected, HandleRules.Normalize(input));

    [Theory]
    [InlineData("ayse", true)]
    [InlineData("a.b_c9", true)]
    [InlineData("ab", false)]
    [InlineData(".ayse", false)]
    [InlineData("ayse.", false)]
    [InlineData("ay..se", false)]
    [InlineData("ayşe", false)]
    [InlineData("ay se", false)]
    [InlineData("abcdefghijabcdefghijabcdefghij1", false)]
    public void IsValidFormat(string handle, bool expected) => Assert.Equal(expected, HandleRules.IsValidFormat(handle));

    [Fact]
    public void IsReserved_BlocksBrandAndStaffNames()
    {
        Assert.True(HandleRules.IsReserved("droblet"));
        Assert.True(HandleRules.IsReserved("admin"));
        Assert.False(HandleRules.IsReserved("ayse"));
    }
}

public class SegmentPolicyTests
{
    [Theory]
    [InlineData(Segment.Women, true)]
    [InlineData(Segment.Men, false)]
    [InlineData(Segment.Teen, false)]
    public void CodeDefault_IsWomenOnly(Segment segment, bool expected) => Assert.Equal(expected, SegmentPolicy.IsAvailable(segment, new SegmentOptions()));

    [Fact]
    public void Configured_WomenAndMen_AreOpen_TeenNever_UnknownIgnored()
    {
        var options = new SegmentOptions { Available = ["Men", " women ", "teen", "kids"] };
        Assert.Equal([Segment.Women, Segment.Men], SegmentPolicy.Available(options));
        Assert.False(SegmentPolicy.IsAvailable(Segment.Teen, options));
        // Nothing usable configured: women only, never an empty list.
        Assert.Equal([Segment.Women], SegmentPolicy.Available(new SegmentOptions { Available = ["teen"] }));
        Assert.Equal([Segment.Women], SegmentPolicy.Available(null));
    }

    [Theory]
    [InlineData(CatalogSegment.Women, Segment.Women, true)]
    [InlineData(CatalogSegment.Women, Segment.Men, false)]
    [InlineData(CatalogSegment.Men, Segment.Men, true)]
    [InlineData(CatalogSegment.Men, Segment.Women, false)]
    [InlineData(CatalogSegment.Unisex, Segment.Women, true)]
    [InlineData(CatalogSegment.Unisex, Segment.Men, true)]
    public void Shows_SegmentAndUnisex(CatalogSegment item, Segment user, bool expected) => Assert.Equal(expected, SegmentPolicy.Shows(item, user));

    [Theory]
    [InlineData("backpack", true)]
    [InlineData("laptop-bag", true)]
    [InlineData("luggage", true)]
    [InlineData("handbag", false)]
    [InlineData("tote", false)]
    [InlineData(null, false)]       // type not known yet: hidden from men
    public void MenSeeOnlyMenBagTypes_EvenUnisexOnes_WomenSeeEveryBag(string? bagType, bool men)
    {
        var product = new CatalogProductEntity { Id = "b", Category = ProductCategory.Bag, Segment = CatalogSegment.Unisex, BagType = bagType };
        var piece = new LibraryItemEntity { Id = "l", Category = ItemCategory.Bag, Segment = CatalogSegment.Unisex, BagType = bagType };
        Assert.Equal(men, SegmentPolicy.Shows(product, Segment.Men));
        Assert.Equal(men, SegmentPolicy.Shows(piece, Segment.Men));
        Assert.True(SegmentPolicy.Shows(product, Segment.Women));
        Assert.True(SegmentPolicy.Shows(piece, Segment.Women));
    }

    [Fact]
    public void EditorContent_MayCarryOnlyProductsItsAudienceIsShown()
    {
        CatalogProductEntity P(string id, CatalogSegment segment, ProductCategory category = ProductCategory.Shoes, string? bagType = null) =>
            new() { Id = id, Segment = segment, Category = category, BagType = bagType };
        var heels = P("heels", CatalogSegment.Women);
        var derbies = P("derbies", CatalogSegment.Men);
        var sneakers = P("sneakers", CatalogSegment.Unisex);
        var tote = P("tote", CatalogSegment.Unisex, ProductCategory.Bag, "tote");
        var backpack = P("backpack", CatalogSegment.Unisex, ProductCategory.Bag, "backpack");
        Segment[] both = [Segment.Women, Segment.Men];

        Assert.Equal(["heels", "tote"], FeedRules.SegmentMismatches(Segment.Men, [heels, derbies, sneakers, tote, backpack], both));
        Assert.Equal(["derbies"], FeedRules.SegmentMismatches(Segment.Women, [heels, derbies, sneakers, tote, backpack], both));
        // No segment: every open segment sees it.
        Assert.Equal(["heels", "derbies", "tote"], FeedRules.SegmentMismatches(null, [heels, derbies, sneakers, tote, backpack], both));
        Assert.Empty(FeedRules.SegmentMismatches(null, [heels, tote], [Segment.Women]));
    }

    [Fact]
    public void TheBagRule_LeavesOtherCategoriesAlone_AndTheSegmentStillApplies()
    {
        Assert.True(SegmentPolicy.Shows(new CatalogProductEntity { Id = "s", Category = ProductCategory.Shoes, Segment = CatalogSegment.Unisex }, Segment.Men));
        Assert.False(SegmentPolicy.Shows(new CatalogProductEntity { Id = "b", Category = ProductCategory.Bag, Segment = CatalogSegment.Women, BagType = "backpack" }, Segment.Men));
        Assert.All(SegmentPolicy.MenBagTypes, id => Assert.Equal(ItemCategory.Bag, SubcategoryCatalog.CategoryOf(id)));
    }
}

public class StorageKeysTests
{
    [Fact]
    public void Keys_AreTenantPrefixed()
    {
        Assert.Equal("uploads/tmp/t1/u1", StorageKeys.Upload("t1", "u1"));
        Assert.Equal("tenant/t1/body/p1.jpg", StorageKeys.Photo("t1", PhotoKind.Body, "p1", "jpg"));
        Assert.Equal("tenant/t1/face/p1.png", StorageKeys.Photo("t1", PhotoKind.Face, "p1", "png"));
        Assert.Equal("tenant/t1/tryon/", StorageKeys.TryOnPrefix("t1"));
    }

    [Theory]
    [InlineData("../t2")]
    [InlineData("t1/../t2")]
    [InlineData("")]
    public void Keys_RejectPathTraversal(string segment) =>
        Assert.Throws<ArgumentException>(() => StorageKeys.Upload("t1", segment));

    [Fact]
    public void BelongsToTenant_RejectsOtherTenantsAndPrefixLookalikes()
    {
        Assert.True(StorageKeys.BelongsToTenant("tenant/t1/body/x.jpg", "t1"));
        Assert.False(StorageKeys.BelongsToTenant("tenant/t2/body/x.jpg", "t1"));
        Assert.False(StorageKeys.BelongsToTenant("tenant/t10/body/x.jpg", "t1"));
    }
}

public class DeletionPlanTests
{
    [Fact]
    public void DeletionPlan_CoversEveryTenantScopedEntity()
    {
        var tenantScoped = typeof(TenantEntity).Assembly.GetTypes()
            .Where(t => t is { IsClass: true, Namespace: "Domain.Entity" } && DeletionPlan.IsTenantScoped(t))
            .ToList();

        var missing = tenantScoped.Except(DeletionPlan.TenantScopedEntityTypes).Select(t => t.Name).ToList();

        Assert.NotEmpty(tenantScoped);
        Assert.True(missing.Count == 0, $"Add to DeletionPlan.TenantScopedEntityTypes: {string.Join(", ", missing)}");
    }

    [Fact]
    public void TenantPartitionKeys_AllContainTheTenant()
    {
        var keys = DeletionPlan.TenantPartitionKeys("T123");

        Assert.Equal(DeletionPlan.TenantScopedEntityTypes.Count, keys.Count);
        // Usage events are the one partition keyed by the actor hash instead (pseudonymous: never the tenant id in clear).
        var actor = AnalyticsActorEventEntity.GetPk("T123");
        Assert.Equal($"analytics-actor#{AnalyticsRules.Actor("T123")}", actor);
        Assert.DoesNotContain("T123", actor);
        Assert.All(keys.Where(k => k != actor), k => Assert.StartsWith("tenant#T123#", k));
        Assert.Single(keys, actor);
    }

    [Fact]
    public void PhotoDeletion_CoversBodyFaceTryOnAndPalette_NotItems()
    {
        var prefixes = DeletionPlan.PhotoS3Prefixes("t1");
        Assert.Contains("tenant/t1/body/", prefixes);
        Assert.Contains("tenant/t1/face/", prefixes);
        Assert.Contains("tenant/t1/tryon/", prefixes);
        Assert.DoesNotContain(StorageKeys.ItemsPrefix("t1"), prefixes);

        var pks = DeletionPlan.PhotoPartitionKeys("t1");
        Assert.Contains(TryOnImageEntity.GetPk("t1"), pks);
        Assert.Contains(PaletteResultEntity.GetPk("t1"), pks);
        Assert.Contains(PhotoEntity.GetPk("t1"), pks);
    }

    [Fact]
    public void AccountDeletion_CoversWholeTenantPrefixAndUploads()
    {
        Assert.Equal(["tenant/t1/", "uploads/tmp/t1/", "uploads/import/t1/", "exports/t1/", StorageKeys.PublicItemsRoot("t1")], DeletionPlan.AccountS3Prefixes("t1"));
        Assert.StartsWith("public/dev/items/", StorageKeys.PublicItemsRoot("t1"));   // STAGE unset in tests = dev
    }
}

public class ImageMetadataStripperTests
{
    [Fact]
    public void Strip_Jpeg_RemovesExifAndComment_KeepsImageData()
    {
        var original = TestImages.JpegWithExif();

        var result = ImageMetadataStripper.Strip(original);

        Assert.NotNull(result);
        Assert.Equal(ImageFormat.Jpeg, result.Format);
        Assert.Equal("image/jpeg", result.ContentType);
        Assert.False(TestImages.Contains(result.Data, TestImages.ExifGps));
        Assert.False(TestImages.Contains(result.Data, "secret comment"u8.ToArray()));
        Assert.True(TestImages.Contains(result.Data, "JFIF"u8.ToArray()));
        Assert.True(TestImages.Contains(result.Data, [0x12, 0x34, 0x56, 0x78, 0xFF, 0xD9]));
        Assert.True(result.Data.Length < original.Length);
    }

    [Fact]
    public void Strip_Png_RemovesTextAndExifChunks()
    {
        var result = ImageMetadataStripper.Strip(TestImages.Png(withText: true));

        Assert.NotNull(result);
        Assert.Equal(TestImages.Png(withText: false), result.Data);
    }

    [Theory]
    [InlineData(new byte[] { 0x47, 0x49, 0x46, 0x38, 0x39, 0x61 })] // GIF
    [InlineData(new byte[] { 0x25, 0x50, 0x44, 0x46 })]             // PDF
    [InlineData(new byte[] { 0xFF, 0xD8, 0xFF })]                   // truncated JPEG
    public void Strip_WhenNotSupportedOrBroken_ReturnsNull(byte[] data) => Assert.Null(ImageMetadataStripper.Strip(data));

    [Fact]
    public void Detect_RecognisesHeic_ButStripRejectsIt()
    {
        var heic = new byte[] { 0, 0, 0, 24, (byte)'f', (byte)'t', (byte)'y', (byte)'p', (byte)'h', (byte)'e', (byte)'i', (byte)'c' };

        Assert.Equal(ImageFormat.Heic, ImageMetadataStripper.Detect(heic));
        Assert.Null(ImageMetadataStripper.Strip(heic));
    }
}

public class AffiliateCommissionTests
{
    [Fact]
    public void Terms_UseBrandDealOrNetworkDefault()
    {
        var options = new AffiliateOptions
        {
            DefaultCommissionRateBps = 700,
            Brands = { ["brandA"] = new AffiliateOptions.BrandAffiliateOptions { Source = AffiliateSource.Direct, CommissionRateBps = 1200 } },
        };

        Assert.Equal((AffiliateSource.Direct, 1200), AffiliateCommission.TermsFor(options, "brandA"));
        Assert.Equal((AffiliateSource.Network, 700), AffiliateCommission.TermsFor(options, "other"));
    }

    [Theory]
    [InlineData(100_000, 700, 7_000)]
    [InlineData(99_999, 1200, 11_999)]
    [InlineData(0, 700, 0)]
    [InlineData(-5, 700, 0)]
    public void Calculate_IsFlooredMinorUnits(long amount, int bps, long expected) =>
        Assert.Equal(expected, AffiliateCommission.Calculate(amount, bps));
}

public class UlidTests
{
    [Fact]
    public void New_Is26CharsValidAndTimeSortable()
    {
        var earlier = Ulid.New(new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        var later = Ulid.New(new DateTime(2026, 1, 1, 0, 0, 1, DateTimeKind.Utc));

        Assert.Equal(26, earlier.Length);
        Assert.True(Ulid.IsValid(earlier));
        Assert.True(string.CompareOrdinal(earlier, later) < 0);
        Assert.False(Ulid.IsValid("not-a-ulid"));
    }
}
