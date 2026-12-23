using Domain.Entity;
using Domain.Entity.Base;
using Domain.Enum;
using Domain.Events;
using Domain.Manager;
using Domain.Services;
using Domain.Services.Ai;
using Domain.Services.Styling;
using Infrastructure.Workers;
using Microsoft.Extensions.Logging;

namespace ItemProcessor.Services;

public interface IBeautyRecognitionJobService
{
    Task ProcessAsync(ItemProcessRequestedEvent message, bool isLastAttempt, CancellationToken ct);
}

/// <summary>
/// Güzellik çantası (request 2026-12-23 §4, canvas 12g): the photo of one beauty product → its EXIF-stripped copy under
/// tenant/{id}/beauty/ and one vision call on Ai:FastTextModel (brand, name, type, makeup sub-type and shade, amount).
/// The draft becomes Ready with the suggestions, or Failed (the form opens empty and is filled by hand). No background
/// removal, no image model. A draft deleted meanwhile is never brought back and its photo is removed.
/// </summary>
public sealed class BeautyRecognitionJobService(
    IJobLifecycle jobs,
    IRepository repository,
    IObjectStorage storage,
    IBeautyRecognizer recognizer,
    TimeProvider timeProvider,
    ILogger<BeautyRecognitionJobService> logger) : IBeautyRecognitionJobService
{
    private const long MaxImageBytes = 15 * 1024 * 1024;

    public async Task ProcessAsync(ItemProcessRequestedEvent message, bool isLastAttempt, CancellationToken ct)
    {
        var job = await jobs.StartAsync(message.TenantId, message.JobId, ct);
        if (job is null)
            return;

        var item = await repository.GetAsync<BeautyItemEntity>(BeautyItemEntity.GetPk(message.TenantId), BeautyItemEntity.GetSk(message.DraftId), ct);
        if (item is null)
        {
            await jobs.FailAsync(job, JobFailure.SourceDeleted, ct);
            return;
        }

        try
        {
            if (item.ImageKey is null)
            {
                var uploadKey = StorageKeys.Upload(message.TenantId, message.DraftId);
                var raw = await storage.ReadAsync(uploadKey, MaxImageBytes, ct);
                var clean = raw is null ? null : ImageMetadataStripper.Strip(raw);
                if (clean is null)
                {
                    await FinishAsync(job, item, JobFailure.SourceDeleted, ct);
                    return;
                }

                var key = StorageKeys.BeautyImage(message.TenantId, item.Id, clean.Extension);
                await storage.PutAsync(key, clean.Data, clean.ContentType, ct);
                item.ImageKey = key;
                if (!await SaveExistingAsync(item, ct))
                {
                    await storage.DeleteAsync(key, ct);
                    await jobs.FailAsync(job, JobFailure.SourceDeleted, ct);
                    return;
                }
                await storage.DeleteAsync(uploadKey, ct);
            }

            var image = await storage.ReadAsync(item.ImageKey, MaxImageBytes, ct);
            if (image is null)
            {
                await FinishAsync(job, item, JobFailure.SourceDeleted, ct);
                return;
            }

            var photo = new ImageInput(image, ImageMetadataStripper.Detect(image) switch
            {
                ImageFormat.Png => "image/png",
                ImageFormat.Heic => "image/heic",
                _ => "image/jpeg",
            });
            var suggestion = await recognizer.RecognizeBeautyAsync(photo, Localized.Language(item.Language), ct);
            if (!suggestion.IsBeauty)
            {
                await FinishAsync(job, item, JobFailure.GuardRejected, ct);
                return;
            }

            Apply(item, suggestion);
            if (!await SaveExistingAsync(item, ct))
            {
                await DropAsync(job, item, ct);
                return;
            }
            await jobs.CompleteAsync(job, StylingJson.Serialize(new { beautyId = item.Id, flaggedFields = item.FlaggedFields }), ct);
        }
        catch (Exception ex) when (!WorkerFailure.IsRetryable(ex, isLastAttempt))
        {
            logger.LogWarning(ex, "Beauty job {JobId} failed for tenant {TenantId}", job.Id, job.TenantId);
            await FinishAsync(job, item, JobFailure.ProviderError, ct);
        }
    }

    /// <summary>Suggestions fill only what the user has not typed yet (the form may have been saved meanwhile).</summary>
    public static void Apply(BeautyItemEntity item, BeautySuggestion suggestion)
    {
        item.Brand ??= suggestion.Brand;
        item.Name ??= suggestion.Name;
        item.Type ??= suggestion.Type;
        item.Subtype ??= item.Type == suggestion.Type ? suggestion.Subtype : null;
        if (BeautyCatalog.TakesShade(item.Type))
        {
            item.ShadeName ??= suggestion.ShadeName;
            item.ShadeHex ??= suggestion.ShadeHex;
        }
        item.Amount ??= suggestion.Amount;
        item.FlaggedFields = suggestion.FlaggedFields.ToList();
        item.Status = BeautyItemStatus.Ready;
        item.Failure = null;
    }

    private async Task FinishAsync(JobEntity job, BeautyItemEntity item, JobFailure failure, CancellationToken ct)
    {
        item.Status = BeautyItemStatus.Failed;
        item.Failure = failure;
        if (!await SaveExistingAsync(item, ct))
        {
            await DropAsync(job, item, ct);
            return;
        }
        await jobs.FailAsync(job, failure, ct);
    }

    /// <summary>The draft was deleted while the worker ran: its photo goes too, nothing is written back.</summary>
    private async Task DropAsync(JobEntity job, BeautyItemEntity item, CancellationToken ct)
    {
        if (item.ImageKey is { } key && StorageKeys.BelongsToTenant(key, job.TenantId))
            await storage.DeleteAsync(key, ct);
        await jobs.FailAsync(job, JobFailure.SourceDeleted, ct);
    }

    private async Task<bool> SaveExistingAsync(BeautyItemEntity item, CancellationToken ct)
    {
        item.UpdatedAt = timeProvider.GetUtcNow().UtcDateTime;
        item.Version++;
        return (await repository.TransactWriteAsync([TransactWriteOperation.PutExisting(item)], ct)).Applied;
    }
}
