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

    public static IReadOnlyList<string> SubtypeIds { get; } = MakeupSubtypes.Select(s => s.Id).ToList();

    /// <summary>Sub-types are makeup's only; any other type has none.</summary>
    public static bool IsSubtype(BeautyType? type, string? subtype) =>
        subtype is null || (type == BeautyType.Makeup && SubtypeIds.Contains(subtype));

    /// <summary>A shade (name or colour) is makeup's only.</summary>
    public static bool TakesShade(BeautyType? type) => type is null or BeautyType.Makeup;

    public static bool IsHex(string? value) => value is null || HexPattern().IsMatch(value);

    [GeneratedRegex("^#[0-9A-Fa-f]{6}$")]
    private static partial Regex HexPattern();
}
