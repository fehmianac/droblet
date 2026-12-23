using Domain.Enum;
using Domain.Services.Ai;

namespace Domain.Services;

/// <summary>The model's raw answer for one beauty photo, with its per-field confidence (0..1).</summary>
public sealed record BeautyRecognitionRaw(
    bool IsBeauty,
    string? Brand,
    string? Name,
    BeautyType? Type,
    string? Subtype,
    string? ShadeName,
    string? ShadeHex,
    string? Amount,
    IReadOnlyDictionary<string, double> Confidence);

/// <summary>
/// What a beauty recognition may suggest (canvas 12g): values cut to the form's limits, a sub-type and a shade for makeup
/// only, a valid #RRGGBB or none, and the fields under <see cref="FlagBelow"/> confidence flagged for the form.
/// </summary>
public static class BeautyRecognitionGuard
{
    public const double FlagBelow = 0.6;
    public const string FieldBrand = "brand";
    public const string FieldName = "name";
    public const string FieldType = "type";
    public const string FieldShade = "shade";
    public const string FieldAmount = "amount";

    public static BeautySuggestion Clean(BeautyRecognitionRaw raw)
    {
        if (!raw.IsBeauty)
            return new BeautySuggestion(false, null, null, null, null, null, null, null, []);

        var type = raw.Type;
        var makeup = type == BeautyType.Makeup;
        var subtype = makeup && raw.Subtype is { } s && BeautyCatalog.SubtypeIds.Contains(s) ? s : null;
        var shadeName = makeup ? Cut(raw.ShadeName, BeautyCatalog.MaxShadeName) : null;
        var hex = makeup && raw.ShadeHex is { } h && BeautyCatalog.IsHex(h.Trim()) ? h.Trim().ToUpperInvariant() : null;
        var suggestion = new BeautySuggestion(true,
            Cut(raw.Brand, BeautyCatalog.MaxBrand),
            Cut(raw.Name, BeautyCatalog.MaxName),
            type,
            subtype,
            shadeName,
            hex,
            Cut(raw.Amount, BeautyCatalog.MaxAmount),
            []);

        var flagged = new List<string>();
        void Flag(string field, bool present)
        {
            if (present && raw.Confidence.GetValueOrDefault(field, 0) < FlagBelow)
                flagged.Add(field);
        }
        Flag(FieldBrand, suggestion.Brand is not null);
        Flag(FieldName, suggestion.Name is not null);
        Flag(FieldType, suggestion.Type is not null);
        Flag(FieldShade, suggestion.ShadeName is not null || suggestion.ShadeHex is not null);
        Flag(FieldAmount, suggestion.Amount is not null);
        return suggestion with { FlaggedFields = flagged };
    }

    private static string? Cut(string? value, int max)
    {
        var v = value?.Trim();
        if (string.IsNullOrEmpty(v))
            return null;
        return v.Length <= max ? v : v[..max].TrimEnd();
    }
}
