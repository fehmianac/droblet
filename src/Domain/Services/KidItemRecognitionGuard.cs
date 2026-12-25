using Domain.Enum;
using Domain.Services.Ai;

namespace Domain.Services;

/// <summary>The model's raw answer for one item photo of a child profile, with its per-field confidence (0..1).</summary>
public sealed record KidItemRecognitionRaw(
    bool IsItem,
    bool PersonVisible,
    KidCategory? Category,
    string? Subtype,
    string? Name,
    string? Brand,
    string? Series,
    KidOccasion? Occasion,
    int? AgeMin,
    IReadOnlyDictionary<string, double> Confidence);

/// <summary>
/// What a kids recognition may suggest: nothing at all when a person is visible (the photo is refused and deleted) or no
/// item is found; sub-types only of the category, a series only for plush / figures, an occasion only for clothing / shoes,
/// an age only for cosmetics (0–17); low-confidence fields flagged for the form.
/// </summary>
public static class KidItemRecognitionGuard
{
    public const double FlagBelow = 0.6;
    public static readonly string[] Fields = ["category", "name", "brand", "series", "ageMin"];

    public static KidItemSuggestion Clean(KidItemRecognitionRaw raw)
    {
        if (raw.PersonVisible)
            return new KidItemSuggestion(false, true, null, null, null, null, null, null, null, []);
        if (!raw.IsItem || raw.Category is null)
            return new KidItemSuggestion(false, false, null, null, null, null, null, null, null, []);

        var category = raw.Category;
        var subtype = raw.Subtype is { } s && KidsCatalog.IsSubtype(category, s) ? s : null;
        var suggestion = new KidItemSuggestion(true, false, category, subtype,
            Cut(raw.Name, KidsCatalog.MaxName),
            Cut(raw.Brand, KidsCatalog.MaxBrand),
            KidsCatalog.IsCollection(category) ? Cut(raw.Series, KidsCatalog.MaxSeries) : null,
            KidsCatalog.TakesOccasion(category) ? raw.Occasion : null,
            category == KidCategory.Cosmetics && raw.AgeMin is >= 0 and <= 17 ? raw.AgeMin : null,
            []);

        var flagged = new List<string>();
        void Flag(string field, bool present)
        {
            if (present && raw.Confidence.GetValueOrDefault(field, 0) < FlagBelow)
                flagged.Add(field);
        }
        Flag("category", true);
        Flag("name", suggestion.Name is not null);
        Flag("brand", suggestion.Brand is not null);
        Flag("series", suggestion.Series is not null);
        Flag("ageMin", suggestion.AgeMin is not null);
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
