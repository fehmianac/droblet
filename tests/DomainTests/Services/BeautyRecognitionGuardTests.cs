using Domain.Enum;
using Domain.Services;

namespace DomainTests.Services;

public class BeautyRecognitionGuardTests
{
    private static Dictionary<string, double> Conf(double all) => new() { ["brand"] = all, ["name"] = all, ["type"] = all, ["shade"] = all, ["amount"] = all };

    [Fact]
    public void Makeup_KeepsSubtypeAndShade_FlagsTheUnsureFields()
    {
        var conf = Conf(0.9);
        conf["shade"] = 0.4;
        var s = BeautyRecognitionGuard.Clean(new BeautyRecognitionRaw(true, " MAC ", "Matte Lipstick", BeautyType.Makeup, "lipstick", "Velvet Teddy", "#a8625a", "3 g", conf));
        Assert.Equal(("MAC", "lipstick", "#A8625A"), (s.Brand, s.Subtype, s.ShadeHex));
        Assert.Equal(["shade"], s.FlaggedFields);
    }

    [Fact]
    public void NotMakeup_DropsSubtypeAndShade_BadHexAndUnknownSubtypeAreDropped()
    {
        var perfume = BeautyRecognitionGuard.Clean(new BeautyRecognitionRaw(true, "Jo Malone", "Wood Sage", BeautyType.Fragrance, "lipstick", "x", "#FFFFFF", "100 ml", Conf(0.9)));
        Assert.Equal(((string?)null, (string?)null, (string?)null), (perfume.Subtype, perfume.ShadeName, perfume.ShadeHex));

        var odd = BeautyRecognitionGuard.Clean(new BeautyRecognitionRaw(true, null, "Ruj", BeautyType.Makeup, "warpaint", null, "red", null, Conf(0.9)));
        Assert.Equal(((string?)null, (string?)null), (odd.Subtype, odd.ShadeHex));
    }

    [Fact]
    public void NotBeauty_SuggestsNothing_LongValuesAreCut()
    {
        Assert.False(BeautyRecognitionGuard.Clean(new BeautyRecognitionRaw(false, "MAC", "x", BeautyType.Makeup, null, null, null, null, Conf(1))).IsBeauty);
        var cut = BeautyRecognitionGuard.Clean(new BeautyRecognitionRaw(true, new string('a', 90), null, BeautyType.Skincare, null, null, null, null, Conf(1)));
        Assert.Equal(BeautyCatalog.MaxBrand, cut.Brand!.Length);
    }

    [Theory]
    [InlineData(BeautyType.Makeup, "nail-polish", true)]
    [InlineData(BeautyType.Makeup, "warpaint", false)]
    [InlineData(BeautyType.Skincare, "lipstick", false)]
    [InlineData(BeautyType.Skincare, null, true)]
    public void Subtype_IsMakeupsOnly(BeautyType type, string? subtype, bool valid) => Assert.Equal(valid, BeautyCatalog.IsSubtype(type, subtype));
}
