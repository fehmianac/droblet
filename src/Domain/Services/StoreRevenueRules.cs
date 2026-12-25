using System.Globalization;
using Domain.Entity;
using Domain.Enum;

namespace Domain.Services;

/// <summary>Money of one currency: gross charges, refunds of those charges, net. Minor units (kuruş / cent).</summary>
public sealed record StoreRevenueTotal(string Currency, int Charges, int Refunds, long GrossMinor, long RefundedMinor, long NetMinor);

/// <summary>Counts over every currency; money in the report's primary currency only.</summary>
public sealed record StoreRevenueBucket(string Key, int Charges, int Refunds, long GrossMinor, long NetMinor);

public sealed record StoreRevenueDay(string Day, int NewSubscriptions, int Renewals, int Packs, int Refunds, long GrossMinor, long NetMinor);

public sealed record StoreSubscriberBucket(string Key, int Active);

/// <summary>Subscriptions right now (not limited to the date range).</summary>
public sealed record StoreSubscriberSnapshot(int Active, int GracePeriod, int BillingRetry, IReadOnlyList<StoreSubscriberBucket> ByProduct, IReadOnlyList<StoreSubscriberBucket> ByPlatform);

public sealed record StoreTransactionRow(
    string TransactionId, StorePlatform Platform, string ProductId, StoreProductKind Kind, bool Renewal, bool Trial,
    long? PriceMinor, string? Currency, int Quantity, string? Environment, bool Test, DateTime PaidAt, DateTime? RefundedAt,
    string TenantId, string? TenantName, bool TenantDeleted);

public sealed record StoreRevenueReport(
    string From, string To, bool IncludeTest, int HiddenTest, string PrimaryCurrency,
    IReadOnlyList<StoreRevenueTotal> Totals,
    int Charges, int NewSubscriptions, int Renewals, int Trials, int Packs, int Refunds, int Unpriced,
    IReadOnlyList<StoreRevenueDay> ByDay,
    IReadOnlyList<StoreRevenueBucket> ByProduct,
    IReadOnlyList<StoreRevenueBucket> ByPlatform,
    StoreSubscriberSnapshot Subscribers,
    IReadOnlyList<StoreTransactionRow> Transactions,
    bool TransactionsTruncated);

/// <summary>What the report needs to know about a tenant: name for the list, test flag for the filter, null = deleted.</summary>
public sealed record StoreTenantInfo(string? Name, bool IsTest);

/// <summary>
/// Subscription and credit-pack revenue from StoreLedgerEntity (charges by PaidAt inside the range; a refund counts
/// against the charge it refunds) and the current subscribers from the store EntitlementEntity rows. Test = a store
/// sandbox / Xcode purchase or a test account (TenantEntity.IsTest); hidden unless includeTest. Amounts are gross,
/// before the store's fee.
/// </summary>
public static class StoreRevenueRules
{
    public const int MaxTransactions = 500;
    public const string DefaultCurrency = "TRY";

    public static bool IsTest(string? environment, StoreTenantInfo? tenant) =>
        !string.Equals(environment, StoreRules.ProductionEnvironment, StringComparison.Ordinal) || tenant?.IsTest == true;

    /// <summary>Thousandths → minor units (2-decimal currencies), rounded half away from zero.</summary>
    public static long ToMinor(long milli) => (long)Math.Round(milli / 10m, MidpointRounding.AwayFromZero);

    public static StoreRevenueReport Build(
        IEnumerable<StoreLedgerEntity> ledger,
        IEnumerable<EntitlementEntity> entitlements,
        IReadOnlyDictionary<string, StoreTenantInfo> tenants,
        DateOnly from, DateOnly to, bool includeTest, DateTime now)
    {
        var start = from.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        var end = to.AddDays(1).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        StoreTenantInfo? Tenant(string id) => tenants.GetValueOrDefault(id);

        var inRange = ledger.Where(r => r.PaidAt >= start && r.PaidAt < end).ToList();
        var rows = includeTest ? inRange : inRange.Where(r => !IsTest(r.Environment, Tenant(r.TenantId))).ToList();
        var hidden = inRange.Count - rows.Count;

        var totals = rows.Where(r => r.PriceMilli is not null && r.Currency is not null)
            .GroupBy(r => r.Currency!, StringComparer.Ordinal)
            .Select(g =>
            {
                var gross = g.Sum(Minor);
                var refunded = g.Where(r => r.RefundedAt is not null).Sum(Minor);
                return new StoreRevenueTotal(g.Key, g.Count(), g.Count(r => r.RefundedAt is not null), gross, refunded, gross - refunded);
            })
            .OrderByDescending(t => t.GrossMinor).ThenBy(t => t.Currency, StringComparer.Ordinal)
            .ToList();
        var primary = totals.FirstOrDefault(t => t.Currency == DefaultCurrency)?.Currency ?? totals.FirstOrDefault()?.Currency ?? DefaultCurrency;

        long Gross(IEnumerable<StoreLedgerEntity> set) => set.Where(r => r.Currency == primary).Sum(Minor);
        long Net(IEnumerable<StoreLedgerEntity> set) => set.Where(r => r.Currency == primary && r.RefundedAt is null).Sum(Minor);

        var byDayRows = rows.GroupBy(r => Day(r.PaidAt)).ToDictionary(g => g.Key, g => g.ToList(), StringComparer.Ordinal);
        var byDay = new List<StoreRevenueDay>();
        for (var day = from; day <= to; day = day.AddDays(1))
        {
            var key = Day(day);
            var dayRows = byDayRows.GetValueOrDefault(key) ?? [];
            byDay.Add(new StoreRevenueDay(key,
                dayRows.Count(IsNewSubscription), dayRows.Count(r => r.Kind == StoreProductKind.Subscription && r.Renewal),
                dayRows.Count(r => r.Kind == StoreProductKind.Consumable), dayRows.Count(r => r.RefundedAt is not null),
                Gross(dayRows), Net(dayRows)));
        }

        List<StoreRevenueBucket> Buckets(Func<StoreLedgerEntity, string> key) => rows.GroupBy(key, StringComparer.Ordinal)
            .Select(g => new StoreRevenueBucket(g.Key, g.Count(), g.Count(r => r.RefundedAt is not null), Gross(g), Net(g)))
            .OrderByDescending(b => b.GrossMinor).ThenByDescending(b => b.Charges).ThenBy(b => b.Key, StringComparer.Ordinal)
            .ToList();

        var transactions = rows.OrderByDescending(r => r.PaidAt).ThenBy(r => r.TransactionId, StringComparer.Ordinal).Take(MaxTransactions)
            .Select(r =>
            {
                var tenant = Tenant(r.TenantId);
                return new StoreTransactionRow(r.TransactionId, r.Platform, r.ProductId, r.Kind, r.Renewal, r.Trial,
                    r.PriceMilli is { } milli ? ToMinor(milli * Math.Max(1, r.Quantity)) : null, r.Currency, r.Quantity, r.Environment, IsTest(r.Environment, tenant),
                    r.PaidAt, r.RefundedAt, r.TenantId, tenant?.Name, tenant is null);
            })
            .ToList();

        return new StoreRevenueReport(
            Day(from), Day(to), includeTest, hidden, primary, totals,
            rows.Count, rows.Count(IsNewSubscription), rows.Count(r => r.Kind == StoreProductKind.Subscription && r.Renewal),
            rows.Count(r => r.Trial), rows.Count(r => r.Kind == StoreProductKind.Consumable), rows.Count(r => r.RefundedAt is not null),
            rows.Count(r => r.PriceMilli is null),
            byDay,
            Buckets(r => r.ProductId),
            Buckets(r => r.Platform.ToString().ToLowerInvariant()),
            Subscribers(entitlements, tenants, includeTest, now),
            transactions,
            rows.Count > MaxTransactions);
    }

    public static StoreSubscriberSnapshot Subscribers(IEnumerable<EntitlementEntity> entitlements, IReadOnlyDictionary<string, StoreTenantInfo> tenants,
        bool includeTest, DateTime now)
    {
        var store = entitlements
            .Where(e => e.Source == EntitlementSource.Store && tenants.ContainsKey(e.TenantId))
            .Where(e => includeTest || !IsTest(e.Environment, tenants.GetValueOrDefault(e.TenantId)))
            .ToList();
        var active = store.Where(e => (e.State is null or StoreSubscriptionState.Active or StoreSubscriptionState.GracePeriod) && e.ExpiresAt > now).ToList();
        List<StoreSubscriberBucket> By(Func<EntitlementEntity, string> key) => active.GroupBy(key, StringComparer.Ordinal)
            .Select(g => new StoreSubscriberBucket(g.Key, g.Count()))
            .OrderByDescending(b => b.Active).ThenBy(b => b.Key, StringComparer.Ordinal)
            .ToList();
        return new StoreSubscriberSnapshot(
            active.Count,
            active.Count(e => e.State == StoreSubscriptionState.GracePeriod),
            store.Count(e => e.State == StoreSubscriptionState.BillingRetry),
            By(e => e.ProductId ?? "unknown"),
            By(e => e.Platform?.ToString().ToLowerInvariant() ?? "unknown"));
    }

    private static bool IsNewSubscription(StoreLedgerEntity r) => r.Kind == StoreProductKind.Subscription && !r.Renewal;

    // The store price is per unit (a pack bought twice in one transaction charges twice).
    private static long Minor(StoreLedgerEntity r) => r.PriceMilli is { } milli ? ToMinor(milli * Math.Max(1, r.Quantity)) : 0;

    private static string Day(DateTime at) => Day(DateOnly.FromDateTime(at));

    private static string Day(DateOnly day) => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
}
