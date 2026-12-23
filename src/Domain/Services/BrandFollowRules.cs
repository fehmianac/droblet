using Domain.Entity;

namespace Domain.Services;

/// <summary>
/// "Markalarım" ordering (request 2026-12-23 §2.2, §10): the followed brands' content comes first, the rest after —
/// nothing is hidden. Inside each group the existing order is kept (a followed brand's older post comes before another
/// brand's newer one). Nobody followed = the existing order, every brand alike.
/// </summary>
public static class BrandFollowRules
{
    /// <summary>The most brands one user may follow.</summary>
    public const int MaxFollowed = 200;

    /// <summary>Stable partition: items of a followed brand first, each group in its incoming order.</summary>
    public static List<T> FollowedFirst<T>(IEnumerable<T> ordered, Func<T, IEnumerable<string?>> brandsOf, IReadOnlySet<string> followed)
    {
        var list = ordered.ToList();
        if (followed.Count == 0)
            return list;
        var first = new List<T>();
        var rest = new List<T>();
        foreach (var item in list)
            (brandsOf(item).Any(b => b is not null && followed.Contains(b)) ? first : rest).Add(item);
        first.AddRange(rest);
        return first;
    }

    /// <summary>An editor post's brands: those of its products.</summary>
    public static IEnumerable<string?> BrandsOf(FeedPostEntity post, IReadOnlyDictionary<string, string> brandOfProduct) =>
        post.ProductIds.Select(id => brandOfProduct.GetValueOrDefault(id));
}
