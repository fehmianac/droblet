using System.Text.Json.Serialization;
using Domain.Entity.Base;
using Domain.Enum;
using Domain.Extensions;

namespace Domain.Entity;

// Çocuk dolabı (request 2026-12-23 §1, docs/api/kids.md). A child profile belongs to the parent's account (the parent's
// tenant): the child has no sign-in, no e-mail, no photo of their own. Every row lives in a partition of the parent's tenant
// and goes with the account (DeletionPlan); the twins in a friend's partitions (friendship, hearts) are removed by
// ICrossTenantCleanup (KidsCrossTenant) before the partitions are deleted.

/// <summary>The parent's side: the PIN that ends child mode, and the parent declaration (versioned, [HUKUK ONAYI] draft).</summary>
public class KidsParentEntity : IEntity
{
    public const string Key = "parent";

    [JsonPropertyName("pk")] public string Pk => GetPk(TenantId);
    [JsonPropertyName("sk")] public string Sk => Key;

    [JsonPropertyName("tenantId")] public string TenantId { get; set; } = null!;
    [JsonPropertyName("pinHash")] public string PinHash { get; set; } = null!;
    [JsonPropertyName("failedPinAttempts")] public int FailedPinAttempts { get; set; }
    [JsonPropertyName("pinLockedUntil")] public DateTime? PinLockedUntil { get; set; }
    [JsonPropertyName("version")] public int Version { get; set; }
    [JsonPropertyName("createdAt")] public DateTime CreatedAt { get; set; }
    [JsonPropertyName("updatedAt")] public DateTime UpdatedAt { get; set; }

    public static string GetPk(string tenantId) => $"tenant#{tenantId}#kids-parent";
}

/// <summary>One child profile. Avatar = an illustration id (KidsCatalog.Avatars), never a photo.</summary>
public class ChildProfileEntity : IEntity
{
    [JsonPropertyName("pk")] public string Pk => GetPk(TenantId);
    [JsonPropertyName("sk")] public string Sk => GetSk(Id);

    [JsonPropertyName("id")] public string Id { get; set; } = null!;
    [JsonPropertyName("tenantId")] public string TenantId { get; set; } = null!;
    [JsonPropertyName("name")] public string Name { get; set; } = null!;
    [JsonPropertyName("birthYear")] public int BirthYear { get; set; }
    [JsonPropertyName("avatar")] public string Avatar { get; set; } = null!;
    /// <summary>The parent's switch: the child's shared pieces are shown to approved friends (off by default).</summary>
    [JsonPropertyName("sharingEnabled")] public bool SharingEnabled { get; set; }
    /// <summary>The parent declaration accepted when the profile was opened ([HUKUK ONAYI] draft version).</summary>
    [JsonPropertyName("consentTextVersion")] public string ConsentTextVersion { get; set; } = null!;
    [JsonPropertyName("confirmedAt")] public DateTime ConfirmedAt { get; set; }
    /// <summary>The friend code currently open for this child (global KidFriendCodeEntity), removed with the profile.</summary>
    [JsonPropertyName("friendCode")] public string? FriendCode { get; set; }
    [JsonPropertyName("version")] public int Version { get; set; }
    [JsonPropertyName("createdAt")] public DateTime CreatedAt { get; set; }
    [JsonPropertyName("updatedAt")] public DateTime UpdatedAt { get; set; }

    public static string GetPk(string tenantId) => $"tenant#{tenantId}#kids";
    public static string GetSk(string childId) => childId;
}

/// <summary>
/// One piece of a child's closet (clothing, shoes, plush, figure, bag, hair accessory, kids cosmetics). Never an adult wardrobe
/// piece. Its photo (tenant/{id}/kids/) is an item photo only — a photo showing a person is refused by recognition and deleted.
/// Never carries a price.
/// </summary>
public class KidItemEntity : IEntity
{
    public const int DraftRetentionDays = 7;

    [JsonPropertyName("pk")] public string Pk => GetPk(TenantId);
    [JsonPropertyName("sk")] public string Sk => GetSk(ChildId, Id);

    [JsonPropertyName("id")] public string Id { get; set; } = null!;
    [JsonPropertyName("tenantId")] public string TenantId { get; set; } = null!;
    [JsonPropertyName("childId")] public string ChildId { get; set; } = null!;
    [JsonPropertyName("status")] public KidItemStatus Status { get; set; }
    [JsonPropertyName("saved")] public bool Saved { get; set; }
    [JsonPropertyName("jobId")] public string? JobId { get; set; }

    [JsonPropertyName("category")] public KidCategory? Category { get; set; }
    /// <summary>KidsCatalog sub-type: clothing top / bottom / dress / outerwear; bag backpack / shoulder-bag / bag-charm; hair clip / tiara / headband.</summary>
    [JsonPropertyName("subtype")] public string? Subtype { get; set; }
    /// <summary>Clothing and shoes: günlük / okul / özel gün.</summary>
    [JsonPropertyName("occasions")] public List<KidOccasion> Occasions { get; set; } = [];
    [JsonPropertyName("name")] public string? Name { get; set; }
    [JsonPropertyName("brand")] public string? Brand { get; set; }
    [JsonPropertyName("brandId")] public string? BrandId { get; set; }
    /// <summary>Plush and figures: the collection series ("The Monsters").</summary>
    [JsonPropertyName("series")] public string? Series { get; set; }
    [JsonPropertyName("colors")] public List<string> Colors { get; set; } = [];
    /// <summary>Kids cosmetics: the maker's minimum age (required for cosmetics).</summary>
    [JsonPropertyName("ageMin")] public int? AgeMin { get; set; }
    /// <summary>Added from the catalog: the product (its public image, its series).</summary>
    [JsonPropertyName("catalogProductId")] public string? CatalogProductId { get; set; }
    [JsonPropertyName("imageKey")] public string? ImageKey { get; set; }
    /// <summary>A catalog product's public image (no expiry).</summary>
    [JsonPropertyName("imageUrl")] public string? ImageUrl { get; set; }
    /// <summary>Shown to approved friends (collection, bags and hair accessories only; KidsCatalog.IsShareable).</summary>
    [JsonPropertyName("shared")] public bool Shared { get; set; }
    [JsonPropertyName("flaggedFields")] public List<string> FlaggedFields { get; set; } = [];
    [JsonPropertyName("language")] public string? Language { get; set; }
    [JsonPropertyName("failure")] public JobFailure? Failure { get; set; }

    [JsonPropertyName("version")] public int Version { get; set; }
    [JsonPropertyName("createdAt")] public DateTime CreatedAt { get; set; }
    [JsonPropertyName("updatedAt")] public DateTime UpdatedAt { get; set; }

    [JsonPropertyName("ttl")] public long? Ttl => Saved ? null : CreatedAt.AddDays(DraftRetentionDays).ToUnixTimeSeconds();

    public static string GetPk(string tenantId) => $"tenant#{tenantId}#kid-item";
    public static string GetSk(string childId, string id) => $"{childId}#{id}";
    public static string ChildPrefix(string childId) => $"{childId}#";
}

/// <summary>A wish of a child: a catalog product (or a missing piece of a series). Goes to the parent; the child cannot buy.</summary>
public class KidWishEntity : IEntity
{
    [JsonPropertyName("pk")] public string Pk => GetPk(TenantId);
    [JsonPropertyName("sk")] public string Sk => GetSk(ChildId, ProductId);

    [JsonPropertyName("tenantId")] public string TenantId { get; set; } = null!;
    [JsonPropertyName("childId")] public string ChildId { get; set; } = null!;
    [JsonPropertyName("productId")] public string ProductId { get; set; } = null!;
    [JsonPropertyName("status")] public KidWishStatus Status { get; set; }
    [JsonPropertyName("createdAt")] public DateTime CreatedAt { get; set; }
    [JsonPropertyName("updatedAt")] public DateTime UpdatedAt { get; set; }

    public static string GetPk(string tenantId) => $"tenant#{tenantId}#kid-wish";
    public static string GetSk(string childId, string productId) => $"{childId}#{productId}";
    public static string ChildPrefix(string childId) => $"{childId}#";
}

/// <summary>
/// A friendship between two child profiles, approved by both parents (one shares the code, the other enters it). Written
/// twice — one row in each parent's partition — with the same <see cref="FriendshipId"/>.
/// </summary>
public class KidFriendEntity : IEntity
{
    [JsonPropertyName("pk")] public string Pk => GetPk(TenantId);
    [JsonPropertyName("sk")] public string Sk => GetSk(ChildId, FriendshipId);

    [JsonPropertyName("tenantId")] public string TenantId { get; set; } = null!;
    [JsonPropertyName("childId")] public string ChildId { get; set; } = null!;
    [JsonPropertyName("friendshipId")] public string FriendshipId { get; set; } = null!;
    [JsonPropertyName("friendTenantId")] public string FriendTenantId { get; set; } = null!;
    [JsonPropertyName("friendChildId")] public string FriendChildId { get; set; } = null!;
    [JsonPropertyName("createdAt")] public DateTime CreatedAt { get; set; }

    public static string GetPk(string tenantId) => $"tenant#{tenantId}#kid-friend";
    public static string GetSk(string childId, string friendshipId) => $"{childId}#{friendshipId}";
    public static string ChildPrefix(string childId) => $"{childId}#";
}

/// <summary>A heart a friend left on a shared piece: in the owner's partition, one per friendship and piece. No message, no name.</summary>
public class KidHeartEntity : IEntity
{
    [JsonPropertyName("pk")] public string Pk => GetPk(TenantId);
    [JsonPropertyName("sk")] public string Sk => GetSk(ChildId, ItemId, FriendshipId);

    /// <summary>The owner of the piece.</summary>
    [JsonPropertyName("tenantId")] public string TenantId { get; set; } = null!;
    [JsonPropertyName("childId")] public string ChildId { get; set; } = null!;
    [JsonPropertyName("itemId")] public string ItemId { get; set; } = null!;
    [JsonPropertyName("friendshipId")] public string FriendshipId { get; set; } = null!;
    [JsonPropertyName("createdAt")] public DateTime CreatedAt { get; set; }

    public static string GetPk(string tenantId) => $"tenant#{tenantId}#kid-heart";
    public static string GetSk(string childId, string itemId, string friendshipId) => $"{childId}#{itemId}#{friendshipId}";
    public static string ChildPrefix(string childId) => $"{childId}#";
    public static string ItemPrefix(string childId, string itemId) => $"{childId}#{itemId}#";
}

/// <summary>An open friend code (global, 7 days): the parent shares it; another parent enters it on their own child's profile.</summary>
public class KidFriendCodeEntity : IEntity
{
    [JsonPropertyName("pk")] public string Pk => GetPk();
    [JsonPropertyName("sk")] public string Sk => GetSk(Code);

    [JsonPropertyName("code")] public string Code { get; set; } = null!;
    [JsonPropertyName("tenantId")] public string TenantId { get; set; } = null!;
    [JsonPropertyName("childId")] public string ChildId { get; set; } = null!;
    [JsonPropertyName("expiresAt")] public DateTime ExpiresAt { get; set; }
    [JsonPropertyName("ttl")] public long Ttl => ExpiresAt.ToUnixTimeSeconds();

    public static string GetPk() => "kids#friend-code";
    public static string GetSk(string code) => code;
}
