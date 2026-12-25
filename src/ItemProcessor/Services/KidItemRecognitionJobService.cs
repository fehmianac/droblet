using Domain.Entity;
using Domain.Entity.Base;
using Domain.Enum;
using Domain.Events;
using Domain.Manager;
using Domain.Options;
using Domain.Services;
using Domain.Services.Ai;
using Domain.Services.Styling;
using Infrastructure.Workers;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ItemProcessor.Services;

public interface IKidItemRecognitionJobService
{
    Task ProcessAsync(ItemProcessRequestedEvent message, bool isLastAttempt, CancellationToken ct);
}

/// <summary>
/// Çocuk dolabı (request 2026-12-23 §1.1, docs/api/kids.md §5): the photo of one item of a child profile → its EXIF-stripped
/// copy under tenant/{id}/kids/ and one vision call on Ai:FastTextModel (category incl. plush and figures, sub-type, name,
/// brand, series, occasion, cosmetics age). No background removal, no image model, never a try-on.
/// A photo in which the model sees a person is refused: the photo is deleted at once, nothing it said is kept and the draft
/// fails with personInPhoto (a child's photo is never processed further). Kids:RecognitionEnabled off = no AI call.
/// </summary>
public sealed class KidItemRecognitionJobService(
    IJobLifecycle jobs,
    IRepository repository,
    IObjectStorage storage,
    IKidItemRecognizer recognizer,
    IOptionsMonitor<KidsOptions> kidsOptions,
    TimeProvider timeProvider,
    ILogger<KidItemRecognitionJobService> logger) : IKidItemRecognitionJobService
{
    private const long MaxImageBytes = 15 * 1024 * 1024;

    public async Task ProcessAsync(ItemProcessRequestedEvent message, bool isLastAttempt, CancellationToken ct)
    {
        var job = await jobs.StartAsync(message.TenantId, message.JobId, ct);
        if (job is null || message.ChildId is not { } childId)
            return;

        var item = await repository.GetAsync<KidItemEntity>(KidItemEntity.GetPk(message.TenantId), KidItemEntity.GetSk(childId, message.DraftId), ct);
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

                var key = StorageKeys.KidItemImage(message.TenantId, childId, item.Id, clean.Extension);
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

            // Switched off after the photo was queued: the form opens empty, no AI call (the allowance is released).
            if (!kidsOptions.CurrentValue.RecognitionEnabled)
            {
                item.Status = KidItemStatus.Ready;
                if (!await SaveExistingAsync(item, ct))
                {
                    await DropAsync(job, item, ct);
                    return;
                }
                await jobs.FailAsync(job, JobFailure.GuardRejected, ct);
                return;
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
            var suggestion = await recognizer.RecognizeKidItemAsync(photo, Localized.Language(item.Language), ct);
            if (suggestion.PersonVisible)
            {
                // Never keep a photo with a person on a child profile.
                if (StorageKeys.BelongsToTenant(item.ImageKey, job.TenantId))
                    await storage.DeleteAsync(item.ImageKey, ct);
                item.ImageKey = null;
                logger.LogInformation("Kid item photo {ItemId} refused (person visible) for tenant {TenantId}", item.Id, job.TenantId);
                await FinishAsync(job, item, JobFailure.PersonInPhoto, ct);
                return;
            }
            if (!suggestion.IsItem)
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
            await jobs.CompleteAsync(job, StylingJson.Serialize(new { kidItemId = item.Id, childId, flaggedFields = item.FlaggedFields }), ct);
        }
        catch (Exception ex) when (!WorkerFailure.IsRetryable(ex, isLastAttempt))
        {
            logger.LogWarning(ex, "Kid item job {JobId} failed for tenant {TenantId}", job.Id, job.TenantId);
            await FinishAsync(job, item, JobFailure.ProviderError, ct);
        }
    }

    /// <summary>Suggestions fill only what the parent has not typed yet (the form may have been saved meanwhile).</summary>
    public static void Apply(KidItemEntity item, KidItemSuggestion suggestion)
    {
        item.Category ??= suggestion.Category;
        if (item.Category == suggestion.Category)
            item.Subtype ??= suggestion.Subtype;
        item.Name ??= suggestion.Name;
        item.Brand ??= suggestion.Brand;
        if (KidsCatalog.IsCollection(item.Category))
            item.Series ??= suggestion.Series;
        if (KidsCatalog.TakesOccasion(item.Category) && item.Occasions.Count == 0 && suggestion.Occasion is { } occasion)
            item.Occasions = [occasion];
        if (item.Category == KidCategory.Cosmetics)
            item.AgeMin ??= suggestion.AgeMin;
        item.FlaggedFields = suggestion.FlaggedFields.ToList();
        item.Status = KidItemStatus.Ready;
        item.Failure = null;
    }

    private async Task FinishAsync(JobEntity job, KidItemEntity item, JobFailure failure, CancellationToken ct)
    {
        item.Status = KidItemStatus.Failed;
        item.Failure = failure;
        if (!await SaveExistingAsync(item, ct))
        {
            await DropAsync(job, item, ct);
            return;
        }
        await jobs.FailAsync(job, failure, ct);
    }

    /// <summary>The draft was deleted while the worker ran: its photo goes too, nothing is written back.</summary>
    private async Task DropAsync(JobEntity job, KidItemEntity item, CancellationToken ct)
    {
        if (item.ImageKey is { } key && StorageKeys.BelongsToTenant(key, job.TenantId))
            await storage.DeleteAsync(key, ct);
        await jobs.FailAsync(job, JobFailure.SourceDeleted, ct);
    }

    private async Task<bool> SaveExistingAsync(KidItemEntity item, CancellationToken ct)
    {
        item.UpdatedAt = timeProvider.GetUtcNow().UtcDateTime;
        item.Version++;
        return (await repository.TransactWriteAsync([TransactWriteOperation.PutExisting(item)], ct)).Applied;
    }
}
