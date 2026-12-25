using System.Globalization;
using Domain.Enum;

namespace Domain.Services;

/// <summary>
/// Güzellik 2. faz — "Ürün bitiş / yenileme hatırlatması" (request §4.4, canvas 12g+ / 11g+ / 28d+). A product the user
/// says they opened lasts <see cref="LifetimeMonths"/> once open (theirs, or the default of its type: the usual period
/// after opening printed on packs). The reminder is due <see cref="LeadDays"/> before the time is up. No AI.
/// </summary>
public static class BeautyLifetime
{
    public const int MinMonths = 1;
    public const int MaxMonths = 60;
    /// <summary>The choices the form offers (any value from 1 to 60 is accepted).</summary>
    public static readonly IReadOnlyList<int> Choices = [3, 6, 12, 24, 36];

    /// <summary>Default months once open, by type and (makeup) sub-type.</summary>
    public static int DefaultMonths(BeautyType? type, string? subtype) => type switch
    {
        BeautyType.Makeup => subtype switch
        {
            "mascara" => 3,
            "eyeliner" => 6,
            "powder" or "blush" or "bronzer" or "highlighter" or "eyeshadow" => 24,
            _ => 12,
        },
        BeautyType.Skincare => 6,
        BeautyType.Fragrance => 36,
        _ => 12,
    };

    public static int MonthsOf(int? stored, BeautyType? type, string? subtype) => stored ?? DefaultMonths(type, subtype);

    /// <summary>Days before the end the reminder goes out: a week for short-lived products, two weeks otherwise.</summary>
    public static int LeadDays(int months) => months <= 3 ? 7 : 14;

    public static DateOnly ExpiresOn(DateOnly openedOn, int months) => openedOn.AddMonths(months);

    /// <summary>
    /// The day the reminder is due: <see cref="LeadDays"/> before the end, today when that day has already passed, none
    /// once the time is up (the detail says so; nothing is sent about a product that has already run out).
    /// </summary>
    public static DateOnly? RemindOn(DateOnly openedOn, int months, DateOnly today)
    {
        var expires = ExpiresOn(openedOn, months);
        if (expires <= today)
            return null;
        var due = expires.AddDays(-LeadDays(months));
        return due < today ? today : due;
    }

    /// <summary>The day a bag product's time is up (yyyy-MM-dd); null without an opening day.</summary>
    public static string? ExpiresOnOf(Entity.BeautyItemEntity item) =>
        Parse(item.OpenedOn) is { } opened ? Format(ExpiresOn(opened, MonthsOf(item.LifetimeMonths, item.Type, item.Subtype))) : null;

    public static string Format(DateOnly day) => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    public static DateOnly? Parse(string? value) =>
        DateOnly.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day) ? day : null;

    /// <summary>An opening day the form may send: a real day, not in the future (a day of slack for time zones), not before 2000.</summary>
    public static bool IsValidOpenedOn(string? value, DateOnly today) =>
        Parse(value) is { } day && day <= today.AddDays(1) && day.Year >= 2000;
}
