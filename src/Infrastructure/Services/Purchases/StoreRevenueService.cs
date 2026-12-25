using System.Globalization;
using Domain.Entity;
using Domain.Enum;
using Domain.Manager;
using Domain.Services;

namespace Infrastructure.Services.Purchases;

public interface IStoreRevenueService
{
    Task<StoreRevenueReport> GetReportAsync(DateOnly from, DateOnly to, bool includeTest, CancellationToken ct);
}

/// <summary>
/// Admin subscription revenue: the month partitions of StoreLedgerEntity in the range, and — for the current
/// subscribers — every purchase in StorePurchaseIndexEntity with its store EntitlementEntity. Tenants are read in
/// batches for names and the test flag; a missing tenant is a deleted account.
/// </summary>
public sealed class StoreRevenueService(IRepository repository, TimeProvider timeProvider) : IStoreRevenueService
{
    public async Task<StoreRevenueReport> GetReportAsync(DateOnly from, DateOnly to, bool includeTest, CancellationToken ct)
    {
        var ledger = new List<StoreLedgerEntity>();
        for (var month = new DateOnly(from.Year, from.Month, 1); month <= to; month = month.AddMonths(1))
            ledger.AddRange(await repository.GetAllAsync<StoreLedgerEntity>(StoreLedgerEntity.GetPk(month.ToString("yyyy-MM", CultureInfo.InvariantCulture)), ct));

        var purchases = await repository.GetAllAsync<StorePurchaseIndexEntity>(StorePurchaseIndexEntity.GetPk(), ct);
        var entitlements = purchases.Count == 0
            ? []
            : await repository.BatchGetAsync(purchases
                .Select(p => new EntitlementEntity { TenantId = p.TenantId, Source = EntitlementSource.Store, Id = p.Key })
                .ToList(), ct);

        var tenantIds = ledger.Select(r => r.TenantId).Concat(entitlements.Select(e => e.TenantId)).Distinct(StringComparer.Ordinal).ToList();
        var tenants = tenantIds.Count == 0
            ? new Dictionary<string, StoreTenantInfo>(StringComparer.Ordinal)
            : (await repository.BatchGetAsync(tenantIds.Select(id => new TenantEntity { Id = id }).ToList(), ct))
                .ToDictionary(t => t.Id, t => new StoreTenantInfo(t.DisplayName ?? t.Handle, t.IsTest), StringComparer.Ordinal);

        return StoreRevenueRules.Build(ledger, entitlements, tenants, from, to, includeTest, timeProvider.GetUtcNow().UtcDateTime);
    }
}
