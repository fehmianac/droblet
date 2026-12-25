using System.Globalization;
using Domain.Entity;
using Domain.Enum;
using Domain.Services.Ai;

namespace Domain.Services;

/// <summary>What a tip suggests: one lipstick, one nail polish and one perfume at most.</summary>
public enum BeautyTipKind { Lipstick, NailPolish, Perfume }

public enum BeautyTipSource { Bag, Catalog }

/// <summary>
/// The one line under a tip, built by the app from this code and the look colour it names: ToneOnTone "Kombindeki
/// {renk} ile aynı ailede", Contrast "{renk} ile güzel bir kontrast", NeutralLook "Nötr kombinde öne çıkar", QuietPrint
/// "Desenli kombinde sakin kalır", SoftDay "Gün içi için sakin bir ton", EveningBold "Akşam için belirgin bir ton",
/// Season "Mevsime uygun bir ton", Fresh "{ortam} için hafif bir koku", Rich "{ortam} için yoğun bir koku", Signature
/// "Çantandaki kokun".
/// </summary>
public enum BeautyTipReason { ToneOnTone, Contrast, NeutralLook, QuietPrint, SoftDay, EveningBold, Season, Fresh, Rich, Signature }

/// <summary>A perfume's weight: eau de toilette, cologne, body mist = light; eau de parfum, parfum = rich.</summary>
public enum FragranceWeight { Light, Rich }

/// <summary>One product that may be suggested: from the user's bag or the catalog, with its shade's palette colour or its weight.</summary>
public sealed record BeautyCandidate(string Id, BeautyTipSource Source, BeautyTipKind Kind, string? ColorId, FragranceWeight? Weight, DateTime CreatedAt);

public sealed record BeautyTipPick(BeautyTipKind Kind, BeautyCandidate Candidate, BeautyTipReason Reason, string? LookColorId, int Score);

/// <summary>
/// "Bu kombinle şunu dene" (request §4.4, canvas 14g; owner decision 2026-12-25: rule based, no AI). Colour harmony between
/// the look's piece colours (palette ids) and a shade's nearest palette colour; the perfume by the look's occasion and the
/// season. The user's Güzellik çantası first, the catalog only when nothing in the bag fits. Pure: the service gathers the
/// candidates (segment rules, teens without the catalog) and this decides.
/// </summary>
public static class BeautyTips
{
    /// <summary>A lipstick or a nail polish needs at least this score (a colour that harmonises with something).</summary>
    public const int MinShadeScore = 2;

    private static readonly HashSet<string> NeutralFamilies = new(StringComparer.Ordinal) { "black", "grey", "white", "beige", "brown" };
    /// <summary>Classic colours that read as neutral in a look.</summary>
    private static readonly HashSet<string> NeutralIds = new(StringComparer.Ordinal) { "navy", "denim", "camel" };
    private static readonly HashSet<string> NudeIds = new(StringComparer.Ordinal) { "blush", "peach", "taupe", "camel", "cream", "beige", "brown" };
    private static readonly HashSet<string> StatementFamilies = new(StringComparer.Ordinal) { "red", "purple" };
    private static readonly HashSet<string> StatementIds = new(StringComparer.Ordinal) { "fuchsia", "coral", "orange", "pink" };
    private static readonly HashSet<string> DarkIds = new(StringComparer.Ordinal) { "burgundy", "plum", "chocolate", "brown", "rust", "forest-green", "navy" };
    private static readonly HashSet<string> BrightIds = new(StringComparer.Ordinal) { "coral", "peach", "pink", "fuchsia", "orange", "blush", "turquoise" };

    /// <summary>Shade family → the look families it makes a pleasant contrast with.</summary>
    private static readonly Dictionary<string, string[]> Contrasts = new(StringComparer.Ordinal)
    {
        ["red"] = ["blue", "green"],
        ["pink"] = ["green", "blue", "grey"],
        ["orange"] = ["blue", "green"],
        ["purple"] = ["green", "yellow", "grey"],
        ["blue"] = ["orange", "brown", "beige", "yellow"],
        ["green"] = ["pink", "red", "brown", "beige"],
        ["yellow"] = ["blue", "purple"],
        ["brown"] = ["blue", "green"],
        ["beige"] = ["blue"],
    };

    /// <summary>Shade family → look families it fights with (never suggested together).</summary>
    private static readonly Dictionary<string, string[]> Clashes = new(StringComparer.Ordinal)
    {
        ["red"] = ["pink", "orange"],
        ["pink"] = ["red", "orange"],
        ["orange"] = ["red", "pink", "purple"],
        ["purple"] = ["orange"],
    };

    /// <summary>The weight a look asks for: office, sport, travel light; dinner, wedding rich; the weekend (or none) by the season.</summary>
    public static FragranceWeight WantedWeight(Occasion? occasion, Season season) => occasion switch
    {
        Occasion.Office or Occasion.Sport or Occasion.Travel => FragranceWeight.Light,
        Occasion.Dinner or Occasion.Wedding => FragranceWeight.Rich,
        _ => season is Season.Spring or Season.Summer ? FragranceWeight.Light : FragranceWeight.Rich,
    };

    public static IReadOnlyList<BeautyTipPick> Pick(IReadOnlyCollection<string> lookColorIds, Occasion? occasion, Season season, IEnumerable<BeautyCandidate> candidates)
    {
        var all = candidates.ToList();
        var result = new List<BeautyTipPick>();
        foreach (var kind in new[] { BeautyTipKind.Lipstick, BeautyTipKind.NailPolish, BeautyTipKind.Perfume })
        {
            var scored = all.Where(c => c.Kind == kind)
                .Select(c => Score(c, lookColorIds, occasion, season))
                .OfType<BeautyTipPick>()
                .Where(p => p.Score >= (kind == BeautyTipKind.Perfume ? 1 : MinShadeScore))
                .ToList();
            // The bag first: a catalog product only when nothing the user owns fits.
            var pool = scored.Any(p => p.Candidate.Source == BeautyTipSource.Bag)
                ? scored.Where(p => p.Candidate.Source == BeautyTipSource.Bag)
                : scored;
            var best = pool.OrderByDescending(p => p.Score)
                .ThenByDescending(p => p.Candidate.CreatedAt)
                .ThenBy(p => p.Candidate.Id, StringComparer.Ordinal)
                .FirstOrDefault();
            if (best is not null)
                result.Add(best);
        }
        return result;
    }

    /// <summary>The candidate's score and reason for this look; null = never suggested here.</summary>
    public static BeautyTipPick? Score(BeautyCandidate candidate, IReadOnlyCollection<string> lookColorIds, Occasion? occasion, Season season)
    {
        if (candidate.Kind == BeautyTipKind.Perfume)
        {
            var wanted = WantedWeight(occasion, season);
            if (candidate.Weight is null)
                // A perfume of unknown weight: only the user's own, as their signature scent.
                return candidate.Source == BeautyTipSource.Bag ? new BeautyTipPick(candidate.Kind, candidate, BeautyTipReason.Signature, null, 1) : null;
            return candidate.Weight == wanted
                ? new BeautyTipPick(candidate.Kind, candidate, wanted == FragranceWeight.Light ? BeautyTipReason.Fresh : BeautyTipReason.Rich, null, 3)
                : null;
        }

        var shade = candidate.ColorId;
        var shadeFamily = ColorCatalog.FamilyOf(shade);
        if (shade is null || shadeFamily is null || shade is ColorCatalog.OtherId or ColorCatalog.MulticolorId)
            return null;

        var multicolor = lookColorIds.Contains(ColorCatalog.MulticolorId);
        var pieces = lookColorIds
            .Where(id => ColorCatalog.IsKnown(id) && id is not (ColorCatalog.OtherId or ColorCatalog.MulticolorId))
            .Distinct(StringComparer.Ordinal)
            .ToList();
        if (pieces.Count == 0 && !multicolor)
            return null; // nothing known about the look's colours

        var families = pieces.Select(id => (Id: id, Family: ColorCatalog.FamilyOf(id)!)).ToList();
        if (Clashes.TryGetValue(shadeFamily, out var clash) && families.Any(f => clash.Contains(f.Family)))
            return null;

        var nude = NudeIds.Contains(shade) || shadeFamily is "beige" or "brown";
        var statement = !nude && (StatementFamilies.Contains(shadeFamily) || StatementIds.Contains(shade));
        var score = 1;
        (int Points, BeautyTipReason Reason, string? Color) why = (0, BeautyTipReason.Season, null);
        void Add(int points, BeautyTipReason reason, string? color)
        {
            score += points;
            if (points > why.Points)
                why = (points, reason, color);
        }

        var neutralLook = !multicolor && families.All(f => NeutralFamilies.Contains(f.Family) || NeutralIds.Contains(f.Id));
        var same = families.FirstOrDefault(f => f.Family == shadeFamily && !NeutralFamilies.Contains(f.Family));
        if (same.Id is not null)
            Add(3, BeautyTipReason.ToneOnTone, same.Id);
        else if (Contrasts.TryGetValue(shadeFamily, out var pairs) && families.FirstOrDefault(f => pairs.Contains(f.Family)) is { Id: not null } contrast)
            Add(2, BeautyTipReason.Contrast, contrast.Id);

        if (neutralLook && families.Count > 0)
            Add(statement ? 2 : nude ? 1 : 0, BeautyTipReason.NeutralLook, null);
        if (multicolor)
        {
            if (nude)
                Add(2, BeautyTipReason.QuietPrint, null);
            else if (statement)
                score -= 2;
        }

        switch (occasion)
        {
            case Occasion.Office or Occasion.Sport:
                if (nude)
                    Add(1, BeautyTipReason.SoftDay, null);
                else if (statement)
                    score -= 1;
                break;
            case Occasion.Dinner or Occasion.Wedding:
                if (statement || DarkIds.Contains(shade))
                    Add(1, BeautyTipReason.EveningBold, null);
                break;
        }

        if ((season is Season.Autumn or Season.Winter && DarkIds.Contains(shade)) || (season is Season.Spring or Season.Summer && BrightIds.Contains(shade)))
            Add(1, BeautyTipReason.Season, null);

        return new BeautyTipPick(candidate.Kind, candidate, why.Reason, why.Color, score);
    }

    // ── What a product is, without an AI call ─────────────────────────────────────────────────────────────────────

    /// <summary>The tip a bag product can be: a lipstick or lip gloss, a nail polish, a perfume; nothing else.</summary>
    public static BeautyTipKind? KindOf(BeautyType? type, string? subtype) => type switch
    {
        BeautyType.Makeup => subtype switch
        {
            "lipstick" or "lip-gloss" => BeautyTipKind.Lipstick,
            "nail-polish" => BeautyTipKind.NailPolish,
            _ => null,
        },
        BeautyType.Fragrance => BeautyTipKind.Perfume,
        _ => null,
    };

    /// <summary>A catalog product's sub-type: the panel's, else read from its name ("Ruj", "Lipstick", "Oje", "EDT" …).</summary>
    public static string? SubtypeOf(CatalogProductEntity product)
    {
        if (product.BeautySubtype is { Length: > 0 } stored)
            return stored;
        var tokens = Tokens(product.Name.Values);
        if (product.Category == ProductCategory.Makeup)
        {
            if (tokens.Any(t => t.StartsWith("ruj", StringComparison.Ordinal) || t.StartsWith("lipstick", StringComparison.Ordinal) || t == "lip" || t.StartsWith("dudak", StringComparison.Ordinal)))
                return tokens.Any(t => t.StartsWith("gloss", StringComparison.Ordinal) || t.StartsWith("parlat", StringComparison.Ordinal)) ? "lip-gloss" : "lipstick";
            if (tokens.Any(t => t.StartsWith("gloss", StringComparison.Ordinal)))
                return "lip-gloss";
            if (tokens.Any(t => t.StartsWith("oje", StringComparison.Ordinal) || t.StartsWith("nail", StringComparison.Ordinal)))
                return "nail-polish";
            return null;
        }
        if (product.Category == ProductCategory.Fragrance)
            return FragranceSubtypeOf(tokens);
        return null;
    }

    public static BeautyTipKind? KindOf(CatalogProductEntity product) => BeautyCatalog.TypeOf(product.Category) is { } type ? KindOf(type, SubtypeOf(product)) : null;

    /// <summary>A perfume's weight from its concentration (sub-type), else from its name; null when nothing says.</summary>
    public static FragranceWeight? WeightOf(string? subtype, IEnumerable<string?> names)
    {
        var concentration = subtype is { Length: > 0 } ? subtype : FragranceSubtypeOf(Tokens(names));
        return concentration switch
        {
            "edt" or "cologne" or "body-mist" => FragranceWeight.Light,
            "edp" or "parfum" => FragranceWeight.Rich,
            _ => null,
        };
    }

    private static string? FragranceSubtypeOf(IReadOnlyList<string> tokens)
    {
        bool Has(string word) => tokens.Contains(word);
        // Light first: "Erkek Parfüm EDT" is an eau de toilette (Turkish "parfüm" is just "perfume").
        if (Has("toilette") || Has("edt"))
            return "edt";
        if (Has("cologne") || Has("kolonya") || Has("kolonyası"))
            return "cologne";
        if (Has("mist") || Has("sprey") || Has("spreyi"))
            return "body-mist";
        if (Has("edp") || (Has("eau") && Has("parfum")) || Has("intense") || Has("elixir") || Has("absolu") || Has("oud"))
            return "edp";
        if (Has("parfum") || Has("extrait"))
            return "parfum";
        return null;
    }

    private static readonly CultureInfo Turkish = CultureInfo.GetCultureInfo("tr-TR");

    private static List<string> Tokens(IEnumerable<string?> texts) => texts
        .Where(t => !string.IsNullOrWhiteSpace(t))
        .SelectMany(t => t!.ToLower(Turkish).SplitWhere(static c => !char.IsLetter(c)))
        .Where(t => t.Length > 0)
        .ToList();

    private static string[] SplitWhere(this string text, Func<char, bool> separator)
    {
        var parts = new List<string>();
        var start = 0;
        for (var i = 0; i <= text.Length; i++)
        {
            if (i < text.Length && !separator(text[i]))
                continue;
            if (i > start)
                parts.Add(text[start..i]);
            start = i + 1;
        }
        return [.. parts];
    }

    /// <summary>The palette colour nearest to a shade (#RRGGBB); null when none.</summary>
    public static string? ColorOfHex(string? hex) =>
        BeautyCatalog.IsHex(hex) && hex is { Length: 7 }
            ? DominantColor.Nearest(Convert.ToByte(hex[1..3], 16), Convert.ToByte(hex[3..5], 16), Convert.ToByte(hex[5..7], 16))
            : null;

    /// <summary>A catalog product's shade colour: its first palette colour (the panel stores the nearest one).</summary>
    public static string? ColorOf(CatalogProductEntity product) => product.Colors.FirstOrDefault(ColorCatalog.IsKnown);

    // ── Refill: the same product in the catalog ───────────────────────────────────────────────────────────────────

    /// <summary>
    /// The catalog product that is the bag product again (same type, brand and name; the same shade preferred), for the
    /// "Yenile" link of the detail and the reminder. Live, beauty, shown to the user's segment; null when none.
    /// </summary>
    public static CatalogProductEntity? Refill(BeautyItemEntity item, IEnumerable<CatalogProductEntity> catalog, IReadOnlyDictionary<string, string> brandNames, Segment segment)
    {
        if (item.Type is not { } type || string.IsNullOrWhiteSpace(item.Brand) || string.IsNullOrWhiteSpace(item.Name))
            return null;
        var category = BeautyCatalog.CategoryOf(type);
        var brand = Normalize(item.Brand);
        var name = Normalize(item.Name);
        var shade = item.ShadeName is { Length: > 0 } s ? Normalize(s) : null;
        return catalog
            .Where(p => !p.Retired && p.Category == category && SegmentPolicy.Shows(p, segment))
            .Where(p => brandNames.TryGetValue(p.BrandId, out var b) && Normalize(b) == brand)
            .Where(p => p.Name.Values.Any(n => n is { Length: > 0 } && SameName(Normalize(n), name)))
            .OrderByDescending(p => shade is not null && p.Shade is { Length: > 0 } ps && Normalize(ps) == shade)
            .ThenByDescending(p => p.CreatedAt)
            .ThenBy(p => p.Id, StringComparer.Ordinal)
            .FirstOrDefault();
    }

    private static bool SameName(string catalog, string bag) =>
        catalog == bag || (bag.Length >= 4 && catalog.Contains(bag, StringComparison.Ordinal)) || (catalog.Length >= 4 && bag.Contains(catalog, StringComparison.Ordinal));

    private static string Normalize(string value) => string.Join(' ', Tokens([value]));
}
