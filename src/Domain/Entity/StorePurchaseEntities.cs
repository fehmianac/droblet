using System.Text.Json.Serialization;
using Domain.Entity.Base;
using Domain.Enum;
using Domain.Extensions;

namespace Domain.Entity;

/// <summary>
/// One store purchase of the tenant (subscription chain or consumable). Key = Apple originalTransactionId (subscription)
/// / transactionId (consumable), Google = SHA-256 of the purchase token. Permanent: it is the idempotency record of a
/// consumable (credits are added once, removed once on refund) and lets restore / notifications re-read the store.
/// </summary>
public class StorePurchaseEntity : IEntity
{
    [JsonPropertyName("pk")] public string Pk => GetPk(TenantId);
    [JsonPropertyName("sk")] public string Sk => GetSk(Platform, Key);

    [JsonPropertyName("tenantId")] public string TenantId { get; set; } = null!;
    [JsonPropertyName("platform")] public StorePlatform Platform { get; set; }
    [JsonPropertyName("key")] public string Key { get; set; } = null!;
    [JsonPropertyName("kind")] public StoreProductKind Kind { get; set; }
    [JsonPropertyName("productId")] public string ProductId { get; set; } = null!;
    [JsonPropertyName("transactionId")] public string? TransactionId { get; set; }
    // Google only: the purchase token (needed to re-read the purchase from the Play Developer API).
    [JsonPropertyName("purchaseToken")] public string? PurchaseToken { get; set; }
    [JsonPropertyName("environment")] public string? Environment { get; set; }
    [JsonPropertyName("credits")] public int Credits { get; set; }
    [JsonPropertyName("creditsGranted")] public bool CreditsGranted { get; set; }
    [JsonPropertyName("creditsRevoked")] public bool CreditsRevoked { get; set; }
    [JsonPropertyName("revokedAt")] public DateTime? RevokedAt { get; set; }
    [JsonPropertyName("createdAt")] public DateTime CreatedAt { get; set; }
    [JsonPropertyName("updatedAt")] public DateTime UpdatedAt { get; set; }

    public static string GetPk(string tenantId) => $"tenant#{tenantId}#storepurchase";
    public static string GetSk(StorePlatform platform, string key) => $"{platform.ToString().ToLowerInvariant()}#{key}";
}

/// <summary>Store purchase → tenant (a store notification carries no user). First verified claim wins.</summary>
public class StorePurchaseIndexEntity : IEntity
{
    [JsonPropertyName("pk")] public string Pk => GetPk();
    [JsonPropertyName("sk")] public string Sk => GetSk(Platform, Key);

    [JsonPropertyName("platform")] public StorePlatform Platform { get; set; }
    [JsonPropertyName("key")] public string Key { get; set; } = null!;
    [JsonPropertyName("tenantId")] public string TenantId { get; set; } = null!;
    [JsonPropertyName("createdAt")] public DateTime CreatedAt { get; set; }
    // Last time the subscription moved to another Droblet account (restore on the device that holds it).
    [JsonPropertyName("transferredAt")] public DateTime? TransferredAt { get; set; }

    public static string GetPk() => "storepurchase";
    public static string GetSk(StorePlatform platform, string key) => $"{platform.ToString().ToLowerInvariant()}#{key}";
}

/// <summary>Processed store notification (Apple notificationUUID / Pub/Sub messageId): a redelivery is a no-op.</summary>
public class StoreNotificationReceiptEntity : IEntity
{
    [JsonPropertyName("pk")] public string Pk => GetPk();
    [JsonPropertyName("sk")] public string Sk => GetSk(Platform, NotificationId);

    [JsonPropertyName("platform")] public StorePlatform Platform { get; set; }
    [JsonPropertyName("notificationId")] public string NotificationId { get; set; } = null!;
    [JsonPropertyName("kind")] public string? Kind { get; set; }
    [JsonPropertyName("createdAt")] public DateTime CreatedAt { get; set; }

    [JsonPropertyName("ttl")] public long Ttl => CreatedAt.AddDays(90).ToUnixTimeSeconds();

    public static string GetPk() => "storenotification";
    public static string GetSk(StorePlatform platform, string id) => $"{platform.ToString().ToLowerInvariant()}#{id}";
}

/// <summary>
/// Global, month-partitioned record of every paid store transaction — a first purchase, each renewal, each credit pack —
/// with what the store says it charged. Basis of the admin subscription revenue report; written once per transaction
/// (StoreLedgerIndexEntity), a refund only sets RefundedAt. Amounts are gross (before the store's fee).
/// </summary>
public class StoreLedgerEntity : IEntity
{
    [JsonPropertyName("pk")] public string Pk => GetPk(Month);
    [JsonPropertyName("sk")] public string Sk => GetSk(Platform, TransactionId);

    /// <summary>yyyy-MM of PaidAt (UTC).</summary>
    [JsonPropertyName("month")] public string Month { get; set; } = null!;
    [JsonPropertyName("platform")] public StorePlatform Platform { get; set; }
    /// <summary>Apple transactionId / Play orderId of this charge.</summary>
    [JsonPropertyName("transactionId")] public string TransactionId { get; set; } = null!;
    /// <summary>StorePurchaseEntity.Key of the purchase (subscription chain) the charge belongs to.</summary>
    [JsonPropertyName("purchaseKey")] public string PurchaseKey { get; set; } = null!;
    [JsonPropertyName("tenantId")] public string TenantId { get; set; } = null!;
    [JsonPropertyName("productId")] public string ProductId { get; set; } = null!;
    [JsonPropertyName("kind")] public StoreProductKind Kind { get; set; }
    /// <summary>A later charge of a subscription chain (not its first purchase).</summary>
    [JsonPropertyName("renewal")] public bool Renewal { get; set; }
    [JsonPropertyName("trial")] public bool Trial { get; set; }
    /// <summary>Thousandths of the currency unit; null = the store did not say.</summary>
    [JsonPropertyName("priceMilli")] public long? PriceMilli { get; set; }
    [JsonPropertyName("currency")] public string? Currency { get; set; }
    [JsonPropertyName("quantity")] public int Quantity { get; set; } = 1;
    [JsonPropertyName("environment")] public string? Environment { get; set; }
    [JsonPropertyName("paidAt")] public DateTime PaidAt { get; set; }
    [JsonPropertyName("refundedAt")] public DateTime? RefundedAt { get; set; }
    [JsonPropertyName("createdAt")] public DateTime CreatedAt { get; set; }
    [JsonPropertyName("updatedAt")] public DateTime UpdatedAt { get; set; }

    public static string GetPk(string month) => $"storeledger#{month}";
    public static string GetSk(StorePlatform platform, string transactionId) => $"{platform.ToString().ToLowerInvariant()}#{transactionId}";
}

/// <summary>Store transaction → its ledger month: one ledger row per transaction, and a refund finds it.</summary>
public class StoreLedgerIndexEntity : IEntity
{
    [JsonPropertyName("pk")] public string Pk => GetPk();
    [JsonPropertyName("sk")] public string Sk => GetSk(Platform, TransactionId);

    [JsonPropertyName("platform")] public StorePlatform Platform { get; set; }
    [JsonPropertyName("transactionId")] public string TransactionId { get; set; } = null!;
    [JsonPropertyName("month")] public string Month { get; set; } = null!;
    [JsonPropertyName("createdAt")] public DateTime CreatedAt { get; set; }

    public static string GetPk() => "storeledgerindex";
    public static string GetSk(StorePlatform platform, string transactionId) => $"{platform.ToString().ToLowerInvariant()}#{transactionId}";
}
