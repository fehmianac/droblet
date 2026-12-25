using System.Text.RegularExpressions;
using Domain.Enum;

namespace Domain.Services;

/// <summary>
/// Güzellik çantası vocabulary (request 2026-12-23 §4, canvas n_guzellik): the makeup sub-types, the field limits and
/// the shade rule (a shade belongs to makeup only).
/// </summary>
public static partial class BeautyCatalog
{
    public const int MaxBrand = 60;
    public const int MaxName = 80;
    public const int MaxShadeName = 40;
    public const int MaxAmount = 20;
    public const int MaxItems = 500;

    public sealed record Subtype(string Id, string Tr, string En);

    public static readonly IReadOnlyList<Subtype> MakeupSubtypes =
    [
        new("lipstick", "Ruj", "Lipstick"),
        new("lip-gloss", "Dudak parlatıcısı", "Lip gloss"),
        new("nail-polish", "Oje", "Nail polish"),
        new("foundation", "Fondöten", "Foundation"),
        new("concealer", "Kapatıcı", "Concealer"),
        new("powder", "Pudra", "Powder"),
        new("blush", "Allık", "Blush"),
        new("bronzer", "Bronzer", "Bronzer"),
        new("highlighter", "Aydınlatıcı", "Highlighter"),
        new("eyeshadow", "Far", "Eyeshadow"),
        new("eyeliner", "Eyeliner", "Eyeliner"),
        new("mascara", "Maskara", "Mascara"),
        new("brow", "Kaş ürünü", "Brow product"),
        new("other", "Diğer", "Other"),
    ];

    /// <summary>The makeup sub-types: the only ones photo recognition picks (AiSchemas).</summary>
    public static IReadOnlyList<string> SubtypeIds { get; } = MakeupSubtypes.Select(s => s.Id).ToList();

    /// <summary>
    /// Fragrance concentration, chosen by hand in the form or in the panel (Güzellik 2. faz, request §4.4): it tells a light
    /// scent (eau de toilette, cologne, body mist) from a rich one (eau de parfum, parfum) for "Bu kombinle şunu dene".
    /// </summary>
    public static readonly IReadOnlyList<Subtype> FragranceSubtypes =
    [
        new("edt", "Eau de toilette", "Eau de toilette"),
        new("edp", "Eau de parfum", "Eau de parfum"),
        new("parfum", "Parfüm (extrait)", "Parfum (extrait)"),
        new("cologne", "Kolonya", "Cologne"),
        new("body-mist", "Vücut spreyi", "Body mist"),
    ];

    public static IReadOnlyList<string> FragranceSubtypeIds { get; } = FragranceSubtypes.Select(s => s.Id).ToList();

    /// <summary>The sub-types a type takes: makeup's and fragrance's; any other type has none.</summary>
    public static IReadOnlyList<string> SubtypesOf(BeautyType? type) => type switch
    {
        BeautyType.Makeup => SubtypeIds,
        BeautyType.Fragrance => FragranceSubtypeIds,
        _ => [],
    };

    /// <summary>Sub-types belong to makeup and fragrance; any other type has none.</summary>
    public static bool IsSubtype(BeautyType? type, string? subtype) =>
        subtype is null || SubtypesOf(type).Contains(subtype);

    public static bool TakesSubtype(BeautyType? type) => type is BeautyType.Makeup or BeautyType.Fragrance;

    /// <summary>The catalog category of a bag type (the five beauty categories).</summary>
    public static ProductCategory CategoryOf(BeautyType type) => type switch
    {
        BeautyType.Makeup => ProductCategory.Makeup,
        BeautyType.Skincare => ProductCategory.Skincare,
        BeautyType.Fragrance => ProductCategory.Fragrance,
        BeautyType.Haircare => ProductCategory.Haircare,
        _ => ProductCategory.Bodycare,
    };

    public static BeautyType? TypeOf(ProductCategory category) => category switch
    {
        ProductCategory.Makeup => BeautyType.Makeup,
        ProductCategory.Skincare => BeautyType.Skincare,
        ProductCategory.Fragrance => BeautyType.Fragrance,
        ProductCategory.Haircare => BeautyType.Haircare,
        ProductCategory.Bodycare => BeautyType.Bodycare,
        _ => null,
    };

    /// <summary>A shade (name or colour) is makeup's only.</summary>
    public static bool TakesShade(BeautyType? type) => type is null or BeautyType.Makeup;

    public static bool IsHex(string? value) => value is null || HexPattern().IsMatch(value);

    [GeneratedRegex("^#[0-9A-Fa-f]{6}$")]
    private static partial Regex HexPattern();
}
