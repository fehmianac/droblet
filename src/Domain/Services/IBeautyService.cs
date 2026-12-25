using Domain.Domain;
using Domain.Enum;
using Domain.Services.Ai;

namespace Domain.Services;

public sealed record BeautyItemDto(
    string Id,
    BeautyItemStatus Status,
    bool Saved,
    string? Brand,
    string? Name,
    BeautyType? Type,
    string? Subtype,
    string? ShadeName,
    string? ShadeHex,
    string? Amount,
    string? ImageUrl,
    IReadOnlyList<string> FlaggedFields,
    JobFailure? Failure,
    string? JobId,
    int Version,
    DateTime CreatedAt,
    DateTime UpdatedAt,
    // Güzellik 2. faz (canvas 11g+): the opening day (yyyy-MM-dd) and the user's months, the type's default months, the
    // day the time is up and the day the reminder is due (null when not opened or already run out).
    string? OpenedOn = null,
    int? LifetimeMonths = null,
    int DefaultLifetimeMonths = 12,
    string? ExpiresOn = null,
    string? RemindOn = null)
{
    /// <summary>GET v1/tenant/beauty/{id} only: the same product in the catalog ("Yenile"); null otherwise and for teens.</summary>
    public ProductDto? Refill { get; init; }
}

/// <param name="UploadId">From POST v1/tenant/item/upload-url; it becomes the product's id.</param>
/// <param name="Manual">true = no recognition: the photo is kept and the form opens empty (no AI, no allowance).</param>
public sealed record StartBeautyCommand(string UploadId, string? RequestId = null, bool Manual = false);

public sealed record SaveBeautyCommand(
    string? Brand,
    string? Name,
    BeautyType? Type,
    string? Subtype,
    string? ShadeName,
    string? ShadeHex,
    string? Amount,
    int? BaseVersion = null,
    // Güzellik 2. faz (canvas 12g+). Omitted (null) keeps the stored value, so older clients do not clear it;
    // openedOn "" clears the opening (no reminder), lifetimeMonths 0 goes back to the type's default.
    string? OpenedOn = null,
    int? LifetimeMonths = null);

/// <summary>
/// One line of "Bu kombinle şunu dene" (canvas 14g): what it is, where it comes from (the bag's product in item, a
/// catalog product in product — opened on its page with "Satın al"), why (reason + the look colour it names) and the
/// shade's palette colour. LookColorName is that colour's name in the user's language, for the reason line.
/// </summary>
public sealed record BeautyTipDto(
    BeautyTipKind Kind,
    BeautyTipSource Source,
    BeautyTipReason Reason,
    string? LookColorId,
    string? ShadeColorId,
    BeautyItemDto? Item,
    ProductDto? Product,
    string? LookColorName = null);

public sealed record BeautyTipsDto(string LookId, Occasion? Occasion, Season Season, IReadOnlyList<BeautyTipDto> Tips);

/// <summary>Güzellik çantası (request 2026-12-23 §4). Never read by outfits, looks, trips, stats or the stylist.</summary>
public interface IBeautyService
{
    Task<IReadOnlyList<BeautyItemDto>> GetAllAsync(string tenantId, CancellationToken ct);
    Task<BeautyItemDto?> GetAsync(string tenantId, string id, CancellationToken ct);
    Task<ServiceResult<BeautyItemDto>> StartAsync(string tenantId, StartBeautyCommand command, string? requestLanguage, CancellationToken ct);
    Task<ServiceResult<BeautyItemDto>> SaveAsync(string tenantId, string id, SaveBeautyCommand command, CancellationToken ct);
    Task<bool> DeleteAsync(string tenantId, string id, CancellationToken ct);
    /// <summary>"Bu kombinle şunu dene" for one of the user's looks (rule based, no AI); null when the look is not theirs.</summary>
    Task<BeautyTipsDto?> GetTipsAsync(string tenantId, string lookId, string? requestLanguage, CancellationToken ct);
}
