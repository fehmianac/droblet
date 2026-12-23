using System.Globalization;
using System.Text.RegularExpressions;
using Domain.Entity;
using Domain.Enum;

namespace Domain.Services;

/// <summary>Which of the profile's sizes a piece takes (request 2026-12-23 §3.1).</summary>
public enum SizeField { None, Top, Bottom, Shoe }

/// <summary>
/// Automatic size (request 2026-12-23 §3.1): a piece added to the wardrobe gets the profile size of its category —
/// suit, jacket, knit, shirt (and dress, coat) the top size; trousers, jeans, skirt the bottom size; shoes the shoe
/// size — and a catalog product the user's size when it is sold in it, else the nearest one it is sold in. The user can
/// always change it.
/// </summary>
public static partial class SizeRules
{
    /// <summary>Bottom size: a letter size or a number (waist 24–40, EU 32–60).</summary>
    public static bool IsBottomSize(string? value) =>
        value is not null && (LetterIndex(value) >= 0 || (Number(value) is { } n && n is >= 24 and <= 60 && n == Math.Floor(n)));

    /// <summary>Shoe size: EU 33–50, halves allowed (38,5 / 38.5).</summary>
    public static bool IsShoeSize(string? value) => value is not null && Number(value) is { } n && n is >= 33 and <= 50 && n * 2 == Math.Floor(n * 2);

    public static SizeField FieldOf(ItemCategory category) => category switch
    {
        ItemCategory.Top or ItemCategory.Outerwear or ItemCategory.Dress => SizeField.Top,
        ItemCategory.Bottom => SizeField.Bottom,
        ItemCategory.Shoes => SizeField.Shoe,
        _ => SizeField.None,
    };

    /// <summary>The profile's size for a piece of this category (null: none stored, or the category takes no size).</summary>
    public static string? ProfileSize(BodyProfileEntity? profile, ItemCategory category) => profile is null ? null : FieldOf(category) switch
    {
        SizeField.Top => profile.Size.ToString(),
        SizeField.Bottom => profile.BottomSize,
        SizeField.Shoe => profile.ShoeSize,
        _ => null,
    };

    /// <summary>
    /// The size to preselect from a product's sizes: the wanted one when offered (in the product's spelling), else the
    /// nearest comparable one (letters by step, numbers by value; a tie goes to the larger), else null. A product
    /// without a size list takes the wanted size as it is.
    /// </summary>
    public static string? Pick(IReadOnlyList<string> offered, string? wanted)
    {
        if (string.IsNullOrWhiteSpace(wanted))
            return offered.Count == 1 ? offered[0] : null;
        if (offered.Count == 0)
            return wanted.Trim();
        var exact = offered.FirstOrDefault(s => string.Equals(s.Trim(), wanted.Trim(), StringComparison.OrdinalIgnoreCase)
            || (Number(s) is { } a && Number(wanted) is { } b && a == b));
        if (exact is not null)
            return exact;
        var target = Rank(wanted);
        if (target is null)
            return null;
        return offered
            .Select(s => (Size: s, Rank: Rank(s)))
            .Where(x => x.Rank is { } r && r.Kind == target.Value.Kind)
            .OrderBy(x => Math.Abs(x.Rank!.Value.Value - target.Value.Value))
            .ThenByDescending(x => x.Rank!.Value.Value)
            .Select(x => x.Size)
            .FirstOrDefault();
    }

    private static (int Kind, double Value)? Rank(string size) =>
        LetterIndex(size) is >= 0 and var i ? (0, i) : Number(size) is { } n ? (1, n) : null;

    private static int LetterIndex(string size)
    {
        var s = size.Trim().ToUpperInvariant().Replace("2XL", "XXL").Replace("3XL", "XXXL").Replace("2XS", "XXS");
        return System.Enum.TryParse<ClothingSize>(s, out var parsed) && System.Enum.IsDefined(parsed) && !int.TryParse(s, out _) ? (int)parsed : -1;
    }

    private static double? Number(string size)
    {
        var m = NumberPattern().Match(size.Trim());
        return m.Success && double.TryParse(m.Groups[1].Value.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var n) ? n : null;
    }

    [GeneratedRegex(@"^(?:W|EU\s?)?(\d{2}(?:[.,]5)?)$", RegexOptions.IgnoreCase)]
    private static partial Regex NumberPattern();
}
