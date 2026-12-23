using Domain.Enum;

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
    DateTime UpdatedAt);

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
    int? BaseVersion = null);

/// <summary>Güzellik çantası (request 2026-12-23 §4). Never read by outfits, looks, trips, stats or the stylist.</summary>
public interface IBeautyService
{
    Task<IReadOnlyList<BeautyItemDto>> GetAllAsync(string tenantId, CancellationToken ct);
    Task<BeautyItemDto?> GetAsync(string tenantId, string id, CancellationToken ct);
    Task<ServiceResult<BeautyItemDto>> StartAsync(string tenantId, StartBeautyCommand command, string? requestLanguage, CancellationToken ct);
    Task<ServiceResult<BeautyItemDto>> SaveAsync(string tenantId, string id, SaveBeautyCommand command, CancellationToken ct);
    Task<bool> DeleteAsync(string tenantId, string id, CancellationToken ct);
}
