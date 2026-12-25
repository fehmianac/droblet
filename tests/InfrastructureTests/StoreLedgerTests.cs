using Domain.Entity;
using Domain.Enum;
using Domain.Services;
using Infrastructure.Services.Purchases;
using Tests.Shared;

namespace InfrastructureTests;

/// <summary>Every store charge lands once in the revenue ledger with the store's price; a refund marks the charge it refunds.</summary>
public class StoreLedgerTests
{
    private static async Task<List<StoreLedgerEntity>> LedgerAsync(PurchaseHarness h)
    {
        var rows = new List<StoreLedgerEntity>();
        foreach (var month in new[] { h.Now.AddMonths(-1), h.Now, h.Now.AddMonths(1) })
            rows.AddRange(await h.Repository.GetAllAsync<StoreLedgerEntity>(StoreLedgerEntity.GetPk(month.ToString("yyyy-MM"))));
        return rows;
    }

    private static Dictionary<string, object?> Priced(Dictionary<string, object?> tx, long priceMilli, string currency = "TRY")
    {
        tx["price"] = priceMilli;
        tx["currency"] = currency;
        return tx;
    }

    [Fact]
    public async Task ApplePurchase_RenewalAndPack_AreRecordedOnce_WithThePrice()
    {
        using var h = new PurchaseHarness();
        var first = h.Chain.Sign(Priced(h.AppleTx(PurchaseHarness.Monthly, "100", "100", h.Now.AddDays(29)), 129_990));
        await h.Sync.PurchaseAsync(PurchaseHarness.Tenant, StorePlatform.Apple, PurchaseHarness.Monthly, first, default);
        await h.Sync.PurchaseAsync(PurchaseHarness.Tenant, StorePlatform.Apple, PurchaseHarness.Monthly, first, default);

        var renewal = Priced(h.AppleTx(PurchaseHarness.Monthly, "101", "100", h.Now.AddDays(59)), 129_990);
        await h.Sync.HandleAppleAsync(h.AppleNotification("DID_RENEW", null, renewal), default);
        await h.Sync.PurchaseAsync(PurchaseHarness.Tenant, StorePlatform.Apple, PurchaseHarness.Credits20,
            h.Chain.Sign(Priced(h.AppleTx(PurchaseHarness.Credits20, "300", "300", null), 49_990)), default);

        var rows = await LedgerAsync(h);
        Assert.Equal(3, rows.Count);
        var start = rows.Single(r => r.TransactionId == "100");
        Assert.False(start.Renewal);
        Assert.Equal(129_990, start.PriceMilli);
        Assert.Equal("TRY", start.Currency);
        Assert.Equal("100", start.PurchaseKey);
        Assert.Equal(PurchaseHarness.Tenant, start.TenantId);
        Assert.True(rows.Single(r => r.TransactionId == "101").Renewal);
        Assert.Equal(StoreProductKind.Consumable, rows.Single(r => r.TransactionId == "300").Kind);
    }

    [Fact]
    public async Task AppleRefund_MarksTheRefundedCharge()
    {
        using var h = new PurchaseHarness();
        var tx = Priced(h.AppleTx(PurchaseHarness.Monthly, "200", "200", h.Now.AddDays(29)), 129_990);
        await h.Sync.PurchaseAsync(PurchaseHarness.Tenant, StorePlatform.Apple, PurchaseHarness.Monthly, h.Chain.Sign(tx), default);

        var refunded = Priced(h.AppleTx(PurchaseHarness.Monthly, "200", "200", h.Now.AddDays(29), revoked: h.Now), 129_990);
        await h.Sync.HandleAppleAsync(h.AppleNotification("REFUND", null, refunded), default);

        var row = Assert.Single(await LedgerAsync(h));
        Assert.Equal(h.Now, row.RefundedAt!.Value, TimeSpan.FromSeconds(1));
    }

    [Fact]
    public async Task GoogleSubscription_TakesTheRecurringPrice_FreeTrialIsZero_VoidedOrderIsRefunded()
    {
        using var h = new PurchaseHarness();
        h.Play.Subscriptions["tok-1"] = new Dictionary<string, object?>
        {
            ["subscriptionState"] = "SUBSCRIPTION_STATE_ACTIVE",
            ["startTime"] = h.Now.ToString("O"),
            ["latestOrderId"] = "GPA.9",
            ["acknowledgementState"] = "ACKNOWLEDGEMENT_STATE_PENDING",
            ["lineItems"] = new[] { new { productId = PurchaseHarness.Yearly, expiryTime = h.Now.AddDays(7).ToString("O"),
                autoRenewingPlan = new { recurringPrice = new { currencyCode = "TRY", units = "999", nanos = 990_000_000 } },
                offerPhase = new { freeTrial = new { } } } },
            ["externalAccountIdentifiers"] = new { obfuscatedExternalAccountId = StoreAccountToken.FromTenantId(PurchaseHarness.Tenant) },
        };
        await h.Sync.PurchaseAsync(PurchaseHarness.Tenant, StorePlatform.Google, PurchaseHarness.Yearly, "tok-1", default);

        h.Play.Subscriptions["tok-1"] = new Dictionary<string, object?>
        {
            ["subscriptionState"] = "SUBSCRIPTION_STATE_ACTIVE",
            ["startTime"] = h.Now.ToString("O"),
            ["latestOrderId"] = "GPA.9..0",
            ["acknowledgementState"] = "ACKNOWLEDGEMENT_STATE_ACKNOWLEDGED",
            ["lineItems"] = new[] { new { productId = PurchaseHarness.Yearly, expiryTime = h.Now.AddYears(1).ToString("O"),
                autoRenewingPlan = new { recurringPrice = new { currencyCode = "TRY", units = "999", nanos = 990_000_000 } },
                offerPhase = new { basePrice = new { } } } },
            ["externalAccountIdentifiers"] = new { obfuscatedExternalAccountId = StoreAccountToken.FromTenantId(PurchaseHarness.Tenant) },
        };
        await h.Sync.HandleGoogleAsync("m-1", PurchaseHarness.Rtdn(new { subscriptionNotification = new { version = "1.0", notificationType = 2,
            purchaseToken = "tok-1", subscriptionId = PurchaseHarness.Yearly } }), default);
        await h.Sync.HandleGoogleAsync("v-1", PurchaseHarness.Rtdn(new { voidedPurchaseNotification = new { purchaseToken = "tok-1", orderId = "GPA.9..0",
            productType = 1, refundType = 1 } }), default);

        var rows = await LedgerAsync(h);
        var trial = rows.Single(r => r.TransactionId == "GPA.9");
        Assert.True(trial.Trial);
        Assert.Equal(0, trial.PriceMilli);
        Assert.Null(trial.RefundedAt);
        var renewal = rows.Single(r => r.TransactionId == "GPA.9..0");
        Assert.True(renewal.Renewal);
        Assert.Equal(999_990, renewal.PriceMilli);
        Assert.NotNull(renewal.RefundedAt);
    }

    [Fact]
    public async Task PendingPurchase_IsNotACharge()
    {
        using var h = new PurchaseHarness();
        h.Play.Products["tok-p"] = new { purchaseState = 2, consumptionState = 0, orderId = "GPA.P" };
        await h.Sync.PurchaseAsync(PurchaseHarness.Tenant, StorePlatform.Google, PurchaseHarness.Credits20, "tok-p", default);
        Assert.Empty(await LedgerAsync(h));
    }

    [Fact]
    public async Task Report_SumsPerCurrency_CountsRefunds_AndHidesTestPurchases()
    {
        using var h = new PurchaseHarness();
        await h.Sync.PurchaseAsync(PurchaseHarness.Tenant, StorePlatform.Apple, PurchaseHarness.Monthly,
            h.Chain.Sign(Priced(h.AppleTx(PurchaseHarness.Monthly, "500", "500", h.Now.AddDays(29), environment: "Production"), 129_990)), default);
        await h.Sync.PurchaseAsync(PurchaseHarness.Tenant, StorePlatform.Apple, PurchaseHarness.Credits20,
            h.Chain.Sign(Priced(h.AppleTx(PurchaseHarness.Credits20, "501", "501", null), 49_990)), default); // Sandbox

        var service = new StoreRevenueService(h.Repository, h.Clock);
        var today = DateOnly.FromDateTime(h.Now);
        var report = await service.GetReportAsync(today.AddDays(-30), today, includeTest: false, default);

        Assert.Equal(1, report.Charges);
        Assert.Equal(1, report.HiddenTest);
        Assert.Equal(1, report.NewSubscriptions);
        var total = Assert.Single(report.Totals);
        Assert.Equal(12_999, total.GrossMinor);
        Assert.Equal(1, report.Subscribers.Active);
        var row = Assert.Single(report.Transactions);
        Assert.False(row.TenantDeleted);

        var all = await service.GetReportAsync(today.AddDays(-30), today, includeTest: true, default);
        Assert.Equal(2, all.Charges);
        Assert.Equal(1, all.Packs);
        Assert.Equal(12_999 + 4_999, all.Totals.Single().GrossMinor);
    }
}
