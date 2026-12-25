using System.Text.Json.Serialization;
using Domain.Entity.Base;
using Domain.Enum;
using Domain.Extensions;

namespace Domain.Entity;

/// <summary>
/// One product of the user's Güzellik çantası (request 2026-12-23 §4, canvas 10g / 12g / 11g). Never a wardrobe piece:
/// outfits, looks, trips, stats and the stylist never read it. A photo is recognised once (Ai:FastTextModel); until the
/// user saves the form the row is a draft (<see cref="Saved"/> false) that expires after <see cref="DraftRetentionDays"/>.
/// Removed with the account (DeletionPlan) together with its image under tenant/{id}/beauty/.
/// </summary>
public class BeautyItemEntity : IEntity
{
    public const int DraftRetentionDays = 7;

    [JsonPropertyName("pk")] public string Pk => GetPk(TenantId);
    [JsonPropertyName("sk")] public string Sk => GetSk(Id);

    [JsonPropertyName("id")] public string Id { get; set; } = null!;
    [JsonPropertyName("tenantId")] public string TenantId { get; set; } = null!;
    [JsonPropertyName("status")] public BeautyItemStatus Status { get; set; }
    [JsonPropertyName("saved")] public bool Saved { get; set; }
    [JsonPropertyName("jobId")] public string? JobId { get; set; }

    [JsonPropertyName("brand")] public string? Brand { get; set; }
    [JsonPropertyName("name")] public string? Name { get; set; }
    [JsonPropertyName("type")] public BeautyType? Type { get; set; }
    // BeautyCatalog sub-type id (makeup only: lipstick, nail-polish …).
    [JsonPropertyName("subtype")] public string? Subtype { get; set; }
    [JsonPropertyName("shadeName")] public string? ShadeName { get; set; }
    // #RRGGBB, makeup only.
    [JsonPropertyName("shadeHex")] public string? ShadeHex { get; set; }
    // Free text as printed on the pack: "50 ml", "3,5 g".
    [JsonPropertyName("amount")] public string? Amount { get; set; }
    [JsonPropertyName("imageKey")] public string? ImageKey { get; set; }
    // Fields the recognition was unsure of (brand, name, type, subtype, shade, amount): the form marks them.
    [JsonPropertyName("flaggedFields")] public List<string> FlaggedFields { get; set; } = [];
    [JsonPropertyName("language")] public string? Language { get; set; }
    [JsonPropertyName("failure")] public JobFailure? Failure { get; set; }

    // Güzellik 2. faz (request §4.4, canvas 12g+ / 11g+): when the user opened the product (yyyy-MM-dd) and how long it
    // lasts once open (months; null = BeautyLifetime's default for the type). RemindOn is the day the reminder is due,
    // the key of its BeautyReminderEntity row (null = no reminder).
    [JsonPropertyName("openedOn")] public string? OpenedOn { get; set; }
    [JsonPropertyName("lifetimeMonths")] public int? LifetimeMonths { get; set; }
    [JsonPropertyName("remindOn")] public string? RemindOn { get; set; }

    [JsonPropertyName("version")] public int Version { get; set; }
    [JsonPropertyName("createdAt")] public DateTime CreatedAt { get; set; }
    [JsonPropertyName("updatedAt")] public DateTime UpdatedAt { get; set; }

    // A draft nobody saved goes away by itself; a saved product stays.
    [JsonPropertyName("ttl")] public long? Ttl => Saved ? null : CreatedAt.AddDays(DraftRetentionDays).ToUnixTimeSeconds();

    public static string GetPk(string tenantId) => $"tenant#{tenantId}#beauty";
    public static string GetSk(string id) => id;
}

/// <summary>
/// Global index of the beauty reminders that fall due on one day (Güzellik 2. faz, request §4.4): the Notifier's daily run
/// reads today's partition (and the days before it, should a run have been missed) instead of scanning every tenant.
/// Written and moved by BeautyService with the product's <see cref="BeautyItemEntity.RemindOn"/>; removed with the product,
/// by account deletion (found through the products) and, at the latest, by TTL. Ids only: no product name.
/// </summary>
public class BeautyReminderEntity : IEntity
{
    public const int RetentionDays = 30;

    [JsonPropertyName("pk")] public string Pk => GetPk(Day);
    [JsonPropertyName("sk")] public string Sk => GetSk(TenantId, ItemId);

    /// <summary>yyyy-MM-dd: the day the reminder is due.</summary>
    [JsonPropertyName("day")] public string Day { get; set; } = null!;
    [JsonPropertyName("tenantId")] public string TenantId { get; set; } = null!;
    [JsonPropertyName("itemId")] public string ItemId { get; set; } = null!;
    /// <summary>yyyy-MM-dd: the day the product's time is up (part of the send key: a new opening is a new reminder).</summary>
    [JsonPropertyName("expiresOn")] public string ExpiresOn { get; set; } = null!;
    [JsonPropertyName("ttl")] public long Ttl => DateOnly.ParseExact(Day, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture)
        .ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc).AddDays(RetentionDays).ToUnixTimeSeconds();

    public static string GetPk(string day) => $"beautyremind#{day}";
    public static string GetSk(string tenantId, string itemId) => $"{tenantId}#{itemId}";
}
