using Domain.Constant;
using Domain.Domain;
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
    ICatalogService catalog,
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

    public async Task<BeautyItemDto?> GetAsync(string tenantId, string id, CancellationToken ct)
    {
        if (await GetEntityAsync(tenantId, id, ct) is not { } row)
            return null;
        var dto = await ToDtoAsync(row, ct);
        // "Yenile" (canvas 11g+): the same product in the catalog — not for a teen (no commerce).
        if (!row.Saved || await repository.IsTeenTenantAsync(tenantId, ct))
            return dto;
        var refill = BeautyTips.Refill(row, await catalog.GetProductsAsync(ct), await catalog.GetBrandNamesAsync(ct), await repository.UserSegmentAsync(tenantId, ct));
        return refill is null ? dto : dto with { Refill = await catalog.ToDtoAsync(refill, ct) };
    }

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
        var today = DateOnly.FromDateTime(now);
        var previousExpires = ExpiresOn(item);
        var previousRemind = item.RemindOn;
        item.Brand = Clean(command.Brand);
        item.Name = Clean(command.Name);
        item.Type = command.Type;
        item.Subtype = BeautyCatalog.TakesSubtype(command.Type) && BeautyCatalog.IsSubtype(command.Type, command.Subtype) ? command.Subtype : null;
        item.ShadeName = BeautyCatalog.TakesShade(command.Type) ? Clean(command.ShadeName) : null;
        item.ShadeHex = BeautyCatalog.TakesShade(command.Type) ? Clean(command.ShadeHex)?.ToUpperInvariant() : null;
        item.Amount = Clean(command.Amount);
        // Güzellik 2. faz: omitted = kept; "" / 0 clear.
        if (command.OpenedOn is { } opened)
            item.OpenedOn = BeautyLifetime.Parse(opened.Trim()) is { } day ? BeautyLifetime.Format(day) : null;
        if (command.LifetimeMonths is { } months)
            item.LifetimeMonths = months == 0 ? null : months;
        // A reminder already handled (its day is past) stays as it is while the product's time is the same.
        var handled = BeautyLifetime.Parse(previousRemind) is { } was && was < today && previousExpires is not null && previousExpires == ExpiresOn(item);
        item.RemindOn = handled ? previousRemind : RemindOn(item, today);
        item.FlaggedFields = [];
        item.Saved = true;
        item.UpdatedAt = now;
        var previous = item.Version;
        item.Version = previous + 1;

        var writes = new List<TransactWriteOperation> { created ? TransactWriteOperation.Create(item) : TransactWriteOperation.PutExisting(item) };
        if (!handled)
        {
            if (previousRemind is not null && previousRemind != item.RemindOn)
                writes.Add(TransactWriteOperation.Delete(BeautyReminderEntity.GetPk(previousRemind), BeautyReminderEntity.GetSk(tenantId, id)));
            if (item.RemindOn is not null)
                writes.Add(TransactWriteOperation.Put(Reminder(item)));
        }
        if (!(await repository.TransactWriteAsync(writes, ct)).Applied)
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
        if (item.RemindOn is { } day)
            await repository.DeleteAsync(BeautyReminderEntity.GetPk(day), BeautyReminderEntity.GetSk(tenantId, id), ct);
        if (item.ImageKey is { } key && StorageKeys.BelongsToTenant(key, tenantId))
            await storage.DeleteAsync(key, ct);
        return true;
    }

    public async Task<BeautyTipsDto?> GetTipsAsync(string tenantId, string lookId, string? requestLanguage, CancellationToken ct)
    {
        var look = await repository.GetAsync<LookEntity>(LookEntity.GetPk(tenantId), LookEntity.GetSk(lookId), ct);
        if (look is null)
            return null;
        var tenant = await repository.GetAsync<TenantEntity>(TenantEntity.GetPk(), TenantEntity.GetSk(tenantId), ct);
        var language = Localized.Language(tenant?.Language, requestLanguage);
        string? NameOf(string? colorId) => colorId is null ? null : ColorCatalog.Find(colorId)?.ToDto(language).Name;
        var season = SeasonRules.For(DateOnly.FromDateTime(Now));
        var products = await catalog.GetProductsAsync(ct);
        var byId = products.ToDictionary(p => p.Id, StringComparer.Ordinal);

        // The look's colours: its own pieces (an "other" colour by its #hex) and the catalog pieces it holds.
        var colors = new List<string>();
        foreach (var slot in look.Slots)
        {
            if (slot.ItemId is { } itemId && await repository.GetAsync<ItemEntity>(ItemEntity.GetPk(tenantId), ItemEntity.GetSk(itemId), ct) is { } piece)
                colors.AddRange(piece.ColorIds.Select(c => c == ColorCatalog.OtherId ? BeautyTips.ColorOfHex(piece.ColorHex) ?? c : c));
            else if (slot.ProductId is { } productId && byId.TryGetValue(productId, out var product))
                colors.AddRange(product.Colors);
        }

        // The bag first; the catalog (live beauty products of the user's segment) only for adults — teens see no commerce.
        var bag = (await repository.GetAllAsync<BeautyItemEntity>(BeautyItemEntity.GetPk(tenantId), ct)).Where(r => r.Saved).ToList();
        var candidates = bag
            .Select(r => BeautyTips.KindOf(r.Type, r.Subtype) is { } kind
                ? new BeautyCandidate(r.Id, BeautyTipSource.Bag, kind, BeautyTips.ColorOfHex(r.ShadeHex),
                    kind == BeautyTipKind.Perfume ? BeautyTips.WeightOf(r.Subtype, [r.Name, r.Brand]) : null, r.CreatedAt)
                : null)
            .OfType<BeautyCandidate>()
            .ToList();
        if (!await repository.IsTeenTenantAsync(tenantId, ct))
        {
            var segment = await repository.UserSegmentAsync(tenantId, ct);
            candidates.AddRange(products
                .Where(p => !p.Retired && CatalogRules.IsBeauty(p.Category) && SegmentPolicy.Shows(p, segment))
                .Select(p => BeautyTips.KindOf(p) is { } kind
                    ? new BeautyCandidate(p.Id, BeautyTipSource.Catalog, kind, BeautyTips.ColorOf(p),
                        kind == BeautyTipKind.Perfume ? BeautyTips.WeightOf(BeautyTips.SubtypeOf(p), p.Name.Values) : null, p.CreatedAt)
                    : null)
                .OfType<BeautyCandidate>());
        }

        var tips = new List<BeautyTipDto>();
        foreach (var pick in BeautyTips.Pick(colors, look.Occasion, season, candidates))
        {
            var c = pick.Candidate;
            if (c.Source == BeautyTipSource.Bag)
                tips.Add(new BeautyTipDto(pick.Kind, c.Source, pick.Reason, pick.LookColorId, c.ColorId, await ToDtoAsync(bag.First(r => r.Id == c.Id), ct), null, NameOf(pick.LookColorId)));
            else
                tips.Add(new BeautyTipDto(pick.Kind, c.Source, pick.Reason, pick.LookColorId, c.ColorId, null, await catalog.ToDtoAsync(byId[c.Id], ct), NameOf(pick.LookColorId)));
        }
        return new BeautyTipsDto(look.Id, look.Occasion, season, tips);
    }

    /// <summary>The day the product's reminder is due (BeautyLifetime), null without an opening day or once it ran out.</summary>
    internal static string? RemindOn(BeautyItemEntity item, DateOnly today) =>
        BeautyLifetime.Parse(item.OpenedOn) is { } opened
        && BeautyLifetime.RemindOn(opened, BeautyLifetime.MonthsOf(item.LifetimeMonths, item.Type, item.Subtype), today) is { } due
            ? BeautyLifetime.Format(due)
            : null;

    private static string? ExpiresOn(BeautyItemEntity item) => BeautyLifetime.ExpiresOnOf(item);

    private static BeautyReminderEntity Reminder(BeautyItemEntity item) => new()
    {
        Day = item.RemindOn!,
        TenantId = item.TenantId,
        ItemId = item.Id,
        ExpiresOn = ExpiresOn(item)!,
    };

    private Task<BeautyItemEntity?> GetEntityAsync(string tenantId, string id, CancellationToken ct) =>
        repository.GetAsync<BeautyItemEntity>(BeautyItemEntity.GetPk(tenantId), BeautyItemEntity.GetSk(id), ct);

    private async Task<BeautyItemDto> ToDtoAsync(BeautyItemEntity row, CancellationToken ct)
    {
        var url = row.ImageKey is { } key && StorageKeys.BelongsToTenant(key, row.TenantId)
            ? await storage.CreateReadUrlAsync(key, TimeSpan.FromSeconds(photoOptions.CurrentValue.ReadUrlTtlSeconds), ct)
            : null;
        var expires = ExpiresOn(row);
        return new BeautyItemDto(row.Id, row.Status, row.Saved, row.Brand, row.Name, row.Type, row.Subtype, row.ShadeName, row.ShadeHex, row.Amount,
            url, row.FlaggedFields, row.Failure, row.JobId, row.Version, row.CreatedAt, row.UpdatedAt,
            row.OpenedOn, row.LifetimeMonths, BeautyLifetime.DefaultMonths(row.Type, row.Subtype), expires, row.RemindOn);
    }

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
