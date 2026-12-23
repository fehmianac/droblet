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

    [JsonPropertyName("version")] public int Version { get; set; }
    [JsonPropertyName("createdAt")] public DateTime CreatedAt { get; set; }
    [JsonPropertyName("updatedAt")] public DateTime UpdatedAt { get; set; }

    // A draft nobody saved goes away by itself; a saved product stays.
    [JsonPropertyName("ttl")] public long? Ttl => Saved ? null : CreatedAt.AddDays(DraftRetentionDays).ToUnixTimeSeconds();

    public static string GetPk(string tenantId) => $"tenant#{tenantId}#beauty";
    public static string GetSk(string id) => id;
}
