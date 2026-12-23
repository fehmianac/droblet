using Domain.Entity;
using Domain.Enum;
using Domain.Services;

namespace DomainTests.Services;

/// <summary>Request 2026-12-23 §3.1: the automatic size of a wardrobe piece.</summary>
public class SizeRulesTests
{
    [Theory]
    [InlineData(ItemCategory.Top, SizeField.Top)]
    [InlineData(ItemCategory.Outerwear, SizeField.Top)]
    [InlineData(ItemCategory.Dress, SizeField.Top)]
    [InlineData(ItemCategory.Bottom, SizeField.Bottom)]
    [InlineData(ItemCategory.Shoes, SizeField.Shoe)]
    [InlineData(ItemCategory.Bag, SizeField.None)]
    [InlineData(ItemCategory.Accessory, SizeField.None)]
    public void Category_TakesItsProfileField(ItemCategory category, SizeField field) => Assert.Equal(field, SizeRules.FieldOf(category));

    [Fact]
    public void ProfileSize_PerCategory_NullWhenNotGiven()
    {
        var profile = new BodyProfileEntity { Size = ClothingSize.M, BottomSize = "38", ShoeSize = "39.5" };
        Assert.Equal("M", SizeRules.ProfileSize(profile, ItemCategory.Top));
        Assert.Equal("38", SizeRules.ProfileSize(profile, ItemCategory.Bottom));
        Assert.Equal("39.5", SizeRules.ProfileSize(profile, ItemCategory.Shoes));
        Assert.Null(SizeRules.ProfileSize(profile, ItemCategory.Bag));
        Assert.Null(SizeRules.ProfileSize(new BodyProfileEntity { Size = ClothingSize.S }, ItemCategory.Shoes));
        Assert.Null(SizeRules.ProfileSize(null, ItemCategory.Top));
    }

    [Theory]
    [InlineData(new[] { "S", "M", "L" }, "m", "M")]                 // offered: in the product's spelling
    [InlineData(new[] { "XS", "S", "L", "XL" }, "M", "L")]          // nearest, the tie to the larger
    [InlineData(new[] { "XS", "S" }, "XL", "S")]
    [InlineData(new[] { "36", "38", "40" }, "39", "40")]            // numbers by value, the tie to the larger
    [InlineData(new[] { "38", "38.5", "39" }, "38,5", "38.5")]
    [InlineData(new[] { "W30", "W32" }, "31", "W32")]
    [InlineData(new[] { "36", "38" }, "M", null)]                   // a letter cannot be matched to numbers
    [InlineData(new string[0], "M", "M")]                           // no list: the profile size as it is
    [InlineData(new[] { "Standart" }, null, "Standart")]            // one size
    [InlineData(new[] { "S", "M" }, null, null)]
    public void Pick_TheUsersSize_ElseTheNearest(string[] offered, string? wanted, string? expected) =>
        Assert.Equal(expected, SizeRules.Pick(offered, wanted));

    [Theory]
    [InlineData("38", true)]
    [InlineData("M", true)]
    [InlineData("2XL", true)]
    [InlineData("12", false)]
    [InlineData("38.5", false)]
    public void BottomSize(string value, bool valid) => Assert.Equal(valid, SizeRules.IsBottomSize(value));

    [Theory]
    [InlineData("38", true)]
    [InlineData("38,5", true)]
    [InlineData("38.5", true)]
    [InlineData("38.3", false)]
    [InlineData("M", false)]
    [InlineData("60", false)]
    public void ShoeSize(string value, bool valid) => Assert.Equal(valid, SizeRules.IsShoeSize(value));
}
