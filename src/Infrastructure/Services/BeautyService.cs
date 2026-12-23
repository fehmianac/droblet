using Domain.Constant;
using Domain.Entity;
using Domain.Entity.Base;
using Domain.Enum;
using Domain.Events;
using Domain.Extensions;
using Domain.Manager;
using Domain.Options;
using Domain.Services;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Infrastructure.Services;

/// <summary>
/// Güzellik çantası (request 2026-12-23 §4, canvas 10g / 12g / 11g). A photo uploaded through POST item/upload-url starts a
/// draft and one recognition job on the item worker (Ai:FastTextModel, the same lifetime recognition allowance as a
/// wardrobe photo); PUT saves the user's fields and puts the product in the bag. Kept apart from the wardrobe: nothing
/// that builds outfits reads these rows.
/// </summary>
public sealed class BeautyService(
    IRepository repository,
    IObjectStorage storage,
    IEventManager events,
    IEntitlementService entitlements,
    IItemRecognitionQuotaService itemRecognition,
    IAiUsageGuard aiLimits,
    IOptionsMonitor<PhotoOptions> photoOptions,
    TimeProvider timeProvider,
    ILogger<BeautyService> logger) : IBeautyService
{
    private DateTime Now => timeProvider.GetUtcNow().UtcDateTime;

    public async Task<IReadOnlyList<BeautyItemDto>> GetAllAsync(string tenantId, CancellationToken ct)
    {
        var rows = await repository.GetAllAsync<BeautyItemEntity>(BeautyItemEntity.GetPk(tenantId), ct);
        var result = new List<BeautyItemDto>();
        foreach (var row in rows.Where(r => r.Saved).OrderByDescending(r => r.CreatedAt).ThenByDescending(r => r.Id, StringComparer.Ordinal))
            result.Add(await ToDtoAsync(row, ct));
        return result;
    }

    public async Task<BeautyItemDto?> GetAsync(string tenantId, string id, CancellationToken ct) =>
        await GetEntityAsync(tenantId, id, ct) is { } row ? await ToDtoAsync(row, ct) : null;

    public async Task<ServiceResult<BeautyItemDto>> StartAsync(string tenantId, StartBeautyCommand command, string? requestLanguage, CancellationToken ct)
    {
        // Replay of the same request: the draft exists, nothing is queued twice.
        if (await GetEntityAsync(tenantId, command.UploadId, ct) is { } existing)
            return ServiceResult.Accepted(await ToDtoAsync(existing, ct));

        var upload = await repository.GetAsync<ItemUploadEntity>(ItemUploadEntity.GetPk(tenantId), ItemUploadEntity.GetSk(command.UploadId), ct);
        if (upload is null || !StorageKeys.BelongsToTenant(upload.S3Key, tenantId))
            return ServiceResult.NotFound<BeautyItemDto>(ErrorCodes.UploadNotFound);
        if (await storage.HeadAsync(upload.S3Key, ct) is null)
            return ServiceResult.Invalid<BeautyItemDto>(ErrorCodes.UploadMissing);

        var now = Now;
        var language = Localized.Language((await repository.GetAsync<TenantEntity>(TenantEntity.GetPk(), TenantEntity.GetSk(tenantId), ct))?.Language, requestLanguage);
        var item = new BeautyItemEntity { Id = command.UploadId, TenantId = tenantId, Language = language, CreatedAt = now, UpdatedAt = now, Version = 1 };

        if (command.Manual)
        {
            // No AI: the photo is EXIF-stripped here and the form opens empty.
            var raw = await storage.ReadAsync(upload.S3Key, photoOptions.CurrentValue.MaxUploadBytes, ct);
            var clean = raw is null ? null : ImageMetadataStripper.Strip(raw);
            if (clean is null)
                return ServiceResult.Invalid<BeautyItemDto>(ErrorCodes.UploadMissing);
            var key = StorageKeys.BeautyImage(tenantId, item.Id, clean.Extension);
            await storage.PutAsync(key, clean.Data, clean.ContentType, ct);
            item.ImageKey = key;
            item.Status = BeautyItemStatus.Ready;
            if (!(await repository.TransactWriteAsync([TransactWriteOperation.Create(item)], ct)).Applied)
                return ServiceResult.Accepted(await ToDtoAsync((await GetEntityAsync(tenantId, item.Id, ct))!, ct));
            await storage.DeleteAsync(upload.S3Key, ct);
            return ServiceResult.Accepted(await ToDtoAsync(item, ct));
        }

        var decision = await entitlements.CheckAsync(tenantId, Capability.ItemProcessing, ct);
        if (!decision.Allowed)
            return ServiceResult.Forbidden<BeautyItemDto>(decision.Reason ?? ErrorCodes.PremiumRequired);
        if (!await aiLimits.AllowAsync(tenantId, AiCap.ItemRecognition, 1, ct))
            return ServiceResult.TooManyRequests<BeautyItemDto>(ErrorCodes.AiLimitReached);

        var jobId = string.IsNullOrWhiteSpace(command.RequestId) ? Ulid.New(now) : command.RequestId;
        var grant = await itemRecognition.ReserveAsync(tenantId, [jobId], ct);
        if (grant.Granted == 0)
        {
            return grant.DenyReason == ErrorCodes.PremiumRequired
                ? ServiceResult.Forbidden<BeautyItemDto>(ErrorCodes.PremiumRequired)
                : ServiceResult.PaymentRequired<BeautyItemDto>(ErrorCodes.ItemRecognitionLimitReached);
        }

        item.Status = BeautyItemStatus.Recognizing;
        item.JobId = jobId;
        var job = new JobEntity { Id = jobId, TenantId = tenantId, Kind = JobKind.BeautyRecognize, Status = JobStatus.Queued, CreatedAt = now, UpdatedAt = now };
        if (!(await repository.TransactWriteAsync([TransactWriteOperation.Create(item), TransactWriteOperation.Put(job)], ct)).Applied)
        {
            await itemRecognition.ReleaseAsync(tenantId, jobId, ct);
            return ServiceResult.Accepted(await ToDtoAsync((await GetEntityAsync(tenantId, item.Id, ct))!, ct));
        }

        await events.PublishAsync(new ItemProcessRequestedEvent(tenantId, jobId, item.Id, Beauty: true), ct);
        logger.LogInformation("Queued beauty recognition {JobId} for tenant {TenantId}", jobId, tenantId);
        return ServiceResult.Accepted(await ToDtoAsync(item, ct));
    }

    public async Task<ServiceResult<BeautyItemDto>> SaveAsync(string tenantId, string id, SaveBeautyCommand command, CancellationToken ct)
    {
        var item = await GetEntityAsync(tenantId, id, ct);
        if (item is not null && command.BaseVersion is { } baseVersion && baseVersion != item.Version)
            return ServiceResult.Conflict(await ToDtoAsync(item, ct), ErrorCodes.VersionConflict);
        if (item is null || !item.Saved)
        {
            var saved = (await repository.GetAllAsync<BeautyItemEntity>(BeautyItemEntity.GetPk(tenantId), ct)).Count(r => r.Saved);
            if (saved >= BeautyCatalog.MaxItems)
                return ServiceResult.Invalid<BeautyItemDto>(ErrorCodes.BeautyLimitReached);
        }

        var now = Now;
        var created = item is null;
        item ??= new BeautyItemEntity { Id = id, TenantId = tenantId, Status = BeautyItemStatus.Ready, CreatedAt = now };
        var makeup = command.Type == BeautyType.Makeup;
        item.Brand = Clean(command.Brand);
        item.Name = Clean(command.Name);
        item.Type = command.Type;
        item.Subtype = makeup ? command.Subtype : null;
        item.ShadeName = BeautyCatalog.TakesShade(command.Type) ? Clean(command.ShadeName) : null;
        item.ShadeHex = BeautyCatalog.TakesShade(command.Type) ? Clean(command.ShadeHex)?.ToUpperInvariant() : null;
        item.Amount = Clean(command.Amount);
        item.FlaggedFields = [];
        item.Saved = true;
        item.UpdatedAt = now;
        var previous = item.Version;
        item.Version = previous + 1;

        var write = created ? TransactWriteOperation.Create(item) : TransactWriteOperation.PutExisting(item);
        if (!(await repository.TransactWriteAsync([write], ct)).Applied)
        {
            var current = await GetEntityAsync(tenantId, id, ct);
            return current is null ? ServiceResult.NotFound<BeautyItemDto>(ErrorCodes.BeautyNotFound) : ServiceResult.Conflict(await ToDtoAsync(current, ct), ErrorCodes.VersionConflict);
        }
        return created ? ServiceResult.Created(await ToDtoAsync(item, ct)) : ServiceResult.Ok(await ToDtoAsync(item, ct));
    }

    public async Task<bool> DeleteAsync(string tenantId, string id, CancellationToken ct)
    {
        var item = await GetEntityAsync(tenantId, id, ct);
        if (item is null)
            return false;
        await repository.DeleteAsync(item.Pk, item.Sk, ct);
        if (item.ImageKey is { } key && StorageKeys.BelongsToTenant(key, tenantId))
            await storage.DeleteAsync(key, ct);
        return true;
    }

    private Task<BeautyItemEntity?> GetEntityAsync(string tenantId, string id, CancellationToken ct) =>
        repository.GetAsync<BeautyItemEntity>(BeautyItemEntity.GetPk(tenantId), BeautyItemEntity.GetSk(id), ct);

    private async Task<BeautyItemDto> ToDtoAsync(BeautyItemEntity row, CancellationToken ct)
    {
        var url = row.ImageKey is { } key && StorageKeys.BelongsToTenant(key, row.TenantId)
            ? await storage.CreateReadUrlAsync(key, TimeSpan.FromSeconds(photoOptions.CurrentValue.ReadUrlTtlSeconds), ct)
            : null;
        return new BeautyItemDto(row.Id, row.Status, row.Saved, row.Brand, row.Name, row.Type, row.Subtype, row.ShadeName, row.ShadeHex, row.Amount,
            url, row.FlaggedFields, row.Failure, row.JobId, row.Version, row.CreatedAt, row.UpdatedAt);
    }

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
