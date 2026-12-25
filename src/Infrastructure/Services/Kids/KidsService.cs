using System.Security.Cryptography;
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

namespace Infrastructure.Services.Kids;

/// <summary>
/// Çocuk dolabı (request 2026-12-23 §1, docs/api/kids.md). Child profiles live in the parent's account: no sign-in, no e-mail,
/// no photo of the child. Item photos are recognised once (Ai:FastTextModel, the item worker) and refused when a person is in
/// them; nothing here ever returns a price on the child side. Friendships need both parents (one shares a code, the other
/// enters it on their own child's profile); friends see only the shared collection, bags and hair accessories, and leave hearts.
/// </summary>
public sealed class KidsService(
    IRepository repository,
    IObjectStorage storage,
    IEventManager events,
    ICatalogService catalog,
    IPasswordHasher hasher,
    IEntitlementService entitlements,
    IItemRecognitionQuotaService itemRecognition,
    IAiUsageGuard aiLimits,
    IOptionsMonitor<KidsOptions> kidsOptions,
    IOptionsMonitor<PhotoOptions> photoOptions,
    TimeProvider timeProvider,
    ILogger<KidsService> logger) : IKidsService
{
    private const string CodeAlphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";

    private DateTime Now => timeProvider.GetUtcNow().UtcDateTime;
    private DateOnly Today => DateOnly.FromDateTime(Now);
    private KidsOptions Options => kidsOptions.CurrentValue;

    // ── Profiles ────────────────────────────────────────────────────────────────────────────────────────────────────

    public async Task<KidsStateDto> GetStateAsync(string tenantId, CancellationToken ct)
    {
        var options = Options;
        var parent = await ParentAsync(tenantId, ct);
        var profiles = new List<ChildProfileDto>();
        foreach (var child in (await ChildrenAsync(tenantId, ct)).OrderBy(c => c.CreatedAt).ThenBy(c => c.Id, StringComparer.Ordinal))
            profiles.Add(await ToDtoAsync(child, ct));
        return new KidsStateDto(options.Enabled, options.RecognitionEnabled, parent is not null, options.MinAge, options.MaxAge,
            options.ConsentTextVersion, options.MaxProfiles, profiles);
    }

    public async Task<ServiceResult<ChildProfileDto>> CreateAsync(string tenantId, CreateChildCommand command, CancellationToken ct)
    {
        var options = Options;
        if (!options.Enabled)
            return ServiceResult.Invalid<ChildProfileDto>(ErrorCodes.KidsNotAvailable);
        if (!command.ConfirmParent)
            return ServiceResult.Invalid<ChildProfileDto>(ErrorCodes.ParentConfirmationRequired);
        if (!string.Equals(command.ConsentTextVersion, options.ConsentTextVersion, StringComparison.Ordinal))
            return ServiceResult.Conflict<ChildProfileDto>(null, ErrorCodes.ConsentVersionOutdated);
        var age = KidsCatalog.AgeOf(command.BirthYear, Today);
        if (age < options.MinAge || age > options.MaxAge)
            return ServiceResult.Invalid<ChildProfileDto>(ErrorCodes.ChildAgeOutOfRange);
        var children = await ChildrenAsync(tenantId, ct);
        if (children.Count >= options.MaxProfiles)
            return ServiceResult.Invalid<ChildProfileDto>(ErrorCodes.ChildProfileLimitReached);

        var now = Now;
        var operations = new List<TransactWriteOperation>();
        if (await ParentAsync(tenantId, ct) is null)
        {
            if (!IsPin(command.Pin))
                return ServiceResult.Invalid<ChildProfileDto>(ErrorCodes.PinRequired);
            operations.Add(TransactWriteOperation.Create(new KidsParentEntity
            {
                TenantId = tenantId, PinHash = hasher.Hash(command.Pin!), CreatedAt = now, UpdatedAt = now, Version = 1,
            }));
        }

        var child = new ChildProfileEntity
        {
            Id = Ulid.New(now),
            TenantId = tenantId,
            Name = command.Name.Trim(),
            BirthYear = command.BirthYear,
            Avatar = command.Avatar,
            SharingEnabled = false,
            ConsentTextVersion = options.ConsentTextVersion,
            ConfirmedAt = now,
            CreatedAt = now,
            UpdatedAt = now,
            Version = 1,
        };
        operations.Add(TransactWriteOperation.Create(child));
        if (!(await repository.TransactWriteAsync(operations, ct)).Applied)
            return ServiceResult.Conflict<ChildProfileDto>(null, ErrorCodes.VersionConflict);
        logger.LogInformation("Child profile {ChildId} opened for tenant {TenantId}", child.Id, tenantId);
        return ServiceResult.Created(await ToDtoAsync(child, ct));
    }

    public async Task<ChildProfileDto?> GetAsync(string tenantId, string childId, CancellationToken ct) =>
        await ChildAsync(tenantId, childId, ct) is { } child ? await ToDtoAsync(child, ct) : null;

    public async Task<bool> ExistsAsync(string tenantId, string childId, CancellationToken ct) => await ChildAsync(tenantId, childId, ct) is not null;

    public async Task<ServiceResult<ChildProfileDto>> UpdateAsync(string tenantId, string childId, UpdateChildCommand command, CancellationToken ct)
    {
        var child = await ChildAsync(tenantId, childId, ct);
        if (child is null)
            return ServiceResult.NotFound<ChildProfileDto>(ErrorCodes.ChildNotFound);
        if (command.BaseVersion is { } baseVersion && baseVersion != child.Version)
            return ServiceResult.Conflict(await ToDtoAsync(child, ct), ErrorCodes.VersionConflict);
        if (!string.IsNullOrWhiteSpace(command.Name))
            child.Name = command.Name.Trim();
        if (command.Avatar is not null)
            child.Avatar = command.Avatar;
        if (command.SharingEnabled is { } sharing)
            child.SharingEnabled = sharing;
        child.UpdatedAt = Now;
        child.Version++;
        if (!(await repository.TransactWriteAsync([TransactWriteOperation.PutExisting(child)], ct)).Applied)
            return ServiceResult.NotFound<ChildProfileDto>(ErrorCodes.ChildNotFound);
        return ServiceResult.Ok(await ToDtoAsync(child, ct));
    }

    /// <summary>The profile and everything of it: closet (and photos), wishes, friendships (both sides), hearts, the open code.</summary>
    public async Task<bool> DeleteAsync(string tenantId, string childId, CancellationToken ct)
    {
        var child = await ChildAsync(tenantId, childId, ct);
        if (child is null)
            return false;
        foreach (var friend in await FriendRowsAsync(tenantId, childId, ct))
            await KidsCrossTenant.RemoveFriendshipAsync(repository, friend, ct);

        var keys = new List<(string Pk, string Sk)>();
        foreach (var item in await ItemRowsAsync(tenantId, childId, ct))
        {
            keys.Add((item.Pk, item.Sk));
            if (item.ImageKey is { } key && StorageKeys.BelongsToTenant(key, tenantId))
                await storage.DeleteAsync(key, ct);
        }
        keys.AddRange((await WishRowsAsync(tenantId, childId, ct)).Select(w => (w.Pk, w.Sk)));
        keys.AddRange((await repository.GetAllAsync<KidHeartEntity>(KidHeartEntity.GetPk(tenantId), KidHeartEntity.ChildPrefix(childId), SkOperator.BeginsWith, ct))
            .Select(h => (h.Pk, h.Sk)));
        if (child.FriendCode is { } code)
            keys.Add((KidFriendCodeEntity.GetPk(), KidFriendCodeEntity.GetSk(code)));
        keys.Add((child.Pk, child.Sk));
        await repository.BatchDeleteKeysAsync(keys, ct);
        logger.LogInformation("Child profile {ChildId} deleted for tenant {TenantId}", childId, tenantId);
        return true;
    }

    // ── Parent PIN ──────────────────────────────────────────────────────────────────────────────────────────────────

    public async Task<PinResult> VerifyPinAsync(string tenantId, string pin, CancellationToken ct)
    {
        var parent = await ParentAsync(tenantId, ct);
        if (parent is null)
            return new PinResult(PinCheck.NotSet);
        var now = Now;
        var options = Options;
        if (parent.PinLockedUntil is { } locked && locked > now)
            return new PinResult(PinCheck.Locked, 0, locked);

        if (IsPin(pin) && hasher.Verify(pin, parent.PinHash) != PasswordVerification.Failed)
        {
            if (parent.FailedPinAttempts > 0 || parent.PinLockedUntil is not null)
            {
                parent.FailedPinAttempts = 0;
                parent.PinLockedUntil = null;
                await SaveParentAsync(parent, ct);
            }
            return new PinResult(PinCheck.Ok, Math.Max(1, options.PinMaxAttempts));
        }

        parent.FailedPinAttempts++;
        var left = Math.Max(0, Math.Max(1, options.PinMaxAttempts) - parent.FailedPinAttempts);
        if (left == 0)
        {
            parent.FailedPinAttempts = 0;
            parent.PinLockedUntil = now.AddMinutes(Math.Clamp(options.PinLockMinutes, 1, 24 * 60));
        }
        await SaveParentAsync(parent, ct);
        return left == 0 ? new PinResult(PinCheck.Locked, 0, parent.PinLockedUntil) : new PinResult(PinCheck.Incorrect, left);
    }

    public async Task<PinResult> ChangePinAsync(string tenantId, ChangePinCommand command, CancellationToken ct)
    {
        var check = await VerifyPinAsync(tenantId, command.CurrentPin, ct);
        if (check.Outcome != PinCheck.Ok)
            return check;
        var parent = (await ParentAsync(tenantId, ct))!;
        parent.PinHash = hasher.Hash(command.NewPin);
        await SaveParentAsync(parent, ct);
        return check;
    }

    // ── Closet ──────────────────────────────────────────────────────────────────────────────────────────────────────

    public async Task<IReadOnlyList<KidItemDto>> GetItemsAsync(string tenantId, string childId, CancellationToken ct)
    {
        var hearts = await HeartCountsAsync(tenantId, childId, ct);
        var result = new List<KidItemDto>();
        foreach (var item in (await ItemRowsAsync(tenantId, childId, ct)).Where(i => i.Saved).OrderByDescending(i => i.CreatedAt).ThenByDescending(i => i.Id, StringComparer.Ordinal))
            result.Add(await ToDtoAsync(item, hearts.GetValueOrDefault(item.Id), ct));
        return result;
    }

    public async Task<KidItemDto?> GetItemAsync(string tenantId, string childId, string itemId, CancellationToken ct)
    {
        var item = await ItemAsync(tenantId, childId, itemId, ct);
        if (item is null)
            return null;
        var hearts = await HeartCountsAsync(tenantId, childId, ct);
        return await ToDtoAsync(item, hearts.GetValueOrDefault(item.Id), ct);
    }

    public async Task<ServiceResult<KidItemDto>> StartItemAsync(string tenantId, string childId, StartKidItemCommand command, string? requestLanguage, CancellationToken ct)
    {
        if (await ChildAsync(tenantId, childId, ct) is null)
            return ServiceResult.NotFound<KidItemDto>(ErrorCodes.ChildNotFound);
        // Replay of the same request: the draft exists, nothing is queued twice.
        if (await ItemAsync(tenantId, childId, command.UploadId, ct) is { } existing)
            return ServiceResult.Accepted(await ToDtoAsync(existing, 0, ct));

        var upload = await repository.GetAsync<ItemUploadEntity>(ItemUploadEntity.GetPk(tenantId), ItemUploadEntity.GetSk(command.UploadId), ct);
        if (upload is null || !StorageKeys.BelongsToTenant(upload.S3Key, tenantId))
            return ServiceResult.NotFound<KidItemDto>(ErrorCodes.UploadNotFound);
        if (await storage.HeadAsync(upload.S3Key, ct) is null)
            return ServiceResult.Invalid<KidItemDto>(ErrorCodes.UploadMissing);

        var now = Now;
        var language = Localized.Language((await repository.GetAsync<TenantEntity>(TenantEntity.GetPk(), TenantEntity.GetSk(tenantId), ct))?.Language, requestLanguage);
        var item = new KidItemEntity { Id = command.UploadId, TenantId = tenantId, ChildId = childId, Language = language, CreatedAt = now, UpdatedAt = now, Version = 1 };

        if (command.Manual || !Options.RecognitionEnabled)
        {
            // No AI: the photo is EXIF-stripped here and the form opens empty.
            var raw = await storage.ReadAsync(upload.S3Key, photoOptions.CurrentValue.MaxUploadBytes, ct);
            var clean = raw is null ? null : ImageMetadataStripper.Strip(raw);
            if (clean is null)
                return ServiceResult.Invalid<KidItemDto>(ErrorCodes.UploadMissing);
            var key = StorageKeys.KidItemImage(tenantId, childId, item.Id, clean.Extension);
            await storage.PutAsync(key, clean.Data, clean.ContentType, ct);
            item.ImageKey = key;
            item.Status = KidItemStatus.Ready;
            if (!(await repository.TransactWriteAsync([TransactWriteOperation.Create(item)], ct)).Applied)
                return ServiceResult.Accepted(await ToDtoAsync((await ItemAsync(tenantId, childId, item.Id, ct))!, 0, ct));
            await storage.DeleteAsync(upload.S3Key, ct);
            return ServiceResult.Accepted(await ToDtoAsync(item, 0, ct));
        }

        var decision = await entitlements.CheckAsync(tenantId, Capability.ItemProcessing, ct);
        if (!decision.Allowed)
            return ServiceResult.Forbidden<KidItemDto>(decision.Reason ?? ErrorCodes.PremiumRequired);
        if (!await aiLimits.AllowAsync(tenantId, AiCap.ItemRecognition, 1, ct))
            return ServiceResult.TooManyRequests<KidItemDto>(ErrorCodes.AiLimitReached);

        var jobId = string.IsNullOrWhiteSpace(command.RequestId) ? Ulid.New(now) : command.RequestId;
        var grant = await itemRecognition.ReserveAsync(tenantId, [jobId], ct);
        if (grant.Granted == 0)
        {
            return grant.DenyReason == ErrorCodes.PremiumRequired
                ? ServiceResult.Forbidden<KidItemDto>(ErrorCodes.PremiumRequired)
                : ServiceResult.PaymentRequired<KidItemDto>(ErrorCodes.ItemRecognitionLimitReached);
        }

        item.Status = KidItemStatus.Recognizing;
        item.JobId = jobId;
        var job = new JobEntity { Id = jobId, TenantId = tenantId, Kind = JobKind.KidItemRecognize, Status = JobStatus.Queued, CreatedAt = now, UpdatedAt = now };
        if (!(await repository.TransactWriteAsync([TransactWriteOperation.Create(item), TransactWriteOperation.Put(job)], ct)).Applied)
        {
            await itemRecognition.ReleaseAsync(tenantId, jobId, ct);
            return ServiceResult.Accepted(await ToDtoAsync((await ItemAsync(tenantId, childId, item.Id, ct))!, 0, ct));
        }

        await events.PublishAsync(new ItemProcessRequestedEvent(tenantId, jobId, item.Id, ChildId: childId), ct);
        logger.LogInformation("Queued kid item recognition {JobId} for tenant {TenantId}", jobId, tenantId);
        return ServiceResult.Accepted(await ToDtoAsync(item, 0, ct));
    }

    public async Task<ServiceResult<KidItemDto>> AddFromCatalogAsync(string tenantId, string childId, AddKidCatalogItemCommand command, CancellationToken ct)
    {
        var child = await ChildAsync(tenantId, childId, ct);
        if (child is null)
            return ServiceResult.NotFound<KidItemDto>(ErrorCodes.ChildNotFound);
        var product = await catalog.GetProductAsync(command.ProductId, ct);
        if (product is null || !KidsCatalog.IsListable(product) || KidsCatalog.FromProduct(product.Category) is not { } category)
            return ServiceResult.NotFound<KidItemDto>(ErrorCodes.KidProductNotFound);
        if (category == KidCategory.Cosmetics && product.AgeMin > KidsCatalog.AgeOf(child.BirthYear, Today))
            return ServiceResult.Invalid<KidItemDto>(ErrorCodes.KidCosmeticAgeMismatch);
        var items = await ItemRowsAsync(tenantId, childId, ct);
        if (items.Count(i => i.Saved) >= Options.MaxItemsPerChild)
            return ServiceResult.Invalid<KidItemDto>(ErrorCodes.KidItemLimitReached);

        var now = Now;
        var brands = await catalog.GetBrandNamesAsync(ct);
        var language = Localized.Language((await repository.GetAsync<TenantEntity>(TenantEntity.GetPk(), TenantEntity.GetSk(tenantId), ct))?.Language);
        var item = new KidItemEntity
        {
            Id = Ulid.New(now),
            TenantId = tenantId,
            ChildId = childId,
            Status = KidItemStatus.Ready,
            Saved = true,
            Category = category,
            Occasions = KidsCatalog.TakesOccasion(category) ? (command.Occasions ?? []).Distinct().ToList() : [],
            Name = Localized.Resolve(product.Name, language),
            Brand = brands.TryGetValue(product.BrandId, out var brand) ? brand : product.BrandId,
            BrandId = product.BrandId,
            Series = product.Series,
            Colors = product.Colors.Take(KidsCatalog.MaxColors).ToList(),
            AgeMin = product.AgeMin,
            CatalogProductId = product.Id,
            ImageUrl = product.Images.FirstOrDefault(),
            Shared = KidsCatalog.IsShareable(category) && command.Shared == true,
            CreatedAt = now,
            UpdatedAt = now,
            Version = 1,
        };
        await repository.TransactWriteAsync([TransactWriteOperation.Create(item)], ct);
        // A wish for this product is fulfilled.
        if (await repository.GetAsync<KidWishEntity>(KidWishEntity.GetPk(tenantId), KidWishEntity.GetSk(childId, product.Id), ct) is { Status: KidWishStatus.Open } wish)
        {
            wish.Status = KidWishStatus.Bought;
            wish.UpdatedAt = now;
            await repository.SaveAsync(wish, ct);
        }
        return ServiceResult.Created(await ToDtoAsync(item, 0, ct));
    }

    public async Task<ServiceResult<KidItemDto>> SaveItemAsync(string tenantId, string childId, string itemId, SaveKidItemCommand command, CancellationToken ct)
    {
        var child = await ChildAsync(tenantId, childId, ct);
        if (child is null)
            return ServiceResult.NotFound<KidItemDto>(ErrorCodes.ChildNotFound);
        var item = await ItemAsync(tenantId, childId, itemId, ct);
        if (item is not null && command.BaseVersion is { } baseVersion && baseVersion != item.Version)
            return ServiceResult.Conflict(await ToDtoAsync(item, 0, ct), ErrorCodes.VersionConflict);
        if (command.Category == KidCategory.Cosmetics && command.AgeMin > KidsCatalog.AgeOf(child.BirthYear, Today))
            return ServiceResult.Invalid<KidItemDto>(ErrorCodes.KidCosmeticAgeMismatch);
        if (item is null || !item.Saved)
        {
            var saved = (await ItemRowsAsync(tenantId, childId, ct)).Count(i => i.Saved);
            if (saved >= Options.MaxItemsPerChild)
                return ServiceResult.Invalid<KidItemDto>(ErrorCodes.KidItemLimitReached);
        }

        var now = Now;
        var created = item is null;
        item ??= new KidItemEntity { Id = itemId, TenantId = tenantId, ChildId = childId, Status = KidItemStatus.Ready, CreatedAt = now };
        var category = command.Category;
        item.Category = category;
        item.Subtype = KidsCatalog.IsSubtype(category, Clean(command.Subtype)) ? Clean(command.Subtype) : null;
        item.Occasions = KidsCatalog.TakesOccasion(category) ? (command.Occasions ?? []).Distinct().ToList() : [];
        item.Name = Clean(command.Name);
        item.Brand = Clean(command.Brand);
        item.Series = KidsCatalog.IsCollection(category) ? Clean(command.Series) : null;
        item.Colors = (command.Colors ?? []).Select(c => c.Trim().ToLowerInvariant()).Where(ColorCatalog.IsKnown).Distinct().Take(KidsCatalog.MaxColors).ToList();
        item.AgeMin = category == KidCategory.Cosmetics ? command.AgeMin : null;
        item.Shared = KidsCatalog.IsShareable(category) && (command.Shared ?? item.Shared);
        item.FlaggedFields = [];
        item.Saved = true;
        item.UpdatedAt = now;
        item.Version++;

        var write = created ? TransactWriteOperation.Create(item) : TransactWriteOperation.PutExisting(item);
        if (!(await repository.TransactWriteAsync([write], ct)).Applied)
        {
            var current = await ItemAsync(tenantId, childId, itemId, ct);
            return current is null ? ServiceResult.NotFound<KidItemDto>(ErrorCodes.KidItemNotFound) : ServiceResult.Conflict(await ToDtoAsync(current, 0, ct), ErrorCodes.VersionConflict);
        }
        // A piece no longer shared keeps no hearts.
        if (!item.Shared)
            await DeleteHeartsAsync(tenantId, childId, item.Id, ct);
        var hearts = await HeartCountsAsync(tenantId, childId, ct);
        var dto = await ToDtoAsync(item, hearts.GetValueOrDefault(item.Id), ct);
        return created ? ServiceResult.Created(dto) : ServiceResult.Ok(dto);
    }

    public async Task<bool> DeleteItemAsync(string tenantId, string childId, string itemId, CancellationToken ct)
    {
        var item = await ItemAsync(tenantId, childId, itemId, ct);
        if (item is null)
            return false;
        await repository.DeleteAsync(item.Pk, item.Sk, ct);
        await DeleteHeartsAsync(tenantId, childId, itemId, ct);
        if (item.ImageKey is { } key && StorageKeys.BelongsToTenant(key, tenantId))
            await storage.DeleteAsync(key, ct);
        return true;
    }

    // ── Koleksiyonum, Kombinim, catalog ─────────────────────────────────────────────────────────────────────────────

    public async Task<IReadOnlyList<KidShelfDto>> GetShelvesAsync(string tenantId, string childId, string? language, CancellationToken ct)
    {
        var items = await ItemRowsAsync(tenantId, childId, ct);
        var hearts = await HeartCountsAsync(tenantId, childId, ct);
        var wished = (await WishRowsAsync(tenantId, childId, ct)).Where(w => w.Status == KidWishStatus.Open).Select(w => w.ProductId).ToHashSet(StringComparer.Ordinal);
        var shelves = KidsCatalog.Shelves(items, await catalog.GetProductsAsync(ct), await catalog.GetBrandNamesAsync(ct), language);
        var result = new List<KidShelfDto>();
        foreach (var shelf in shelves)
        {
            var owned = new List<KidItemDto>();
            foreach (var item in shelf.Owned)
                owned.Add(await ToDtoAsync(item, hearts.GetValueOrDefault(item.Id), ct));
            var missing = shelf.Missing
                .Select(p => new KidMissingPieceDto(p.Id, Localized.Resolve(p.Name, Localized.Language(language)), p.Images.FirstOrDefault(), wished.Contains(p.Id)))
                .ToList();
            result.Add(new KidShelfDto(shelf.Key, shelf.Brand, shelf.Series, shelf.Category, owned, missing, owned.Count, owned.Count + missing.Count));
        }
        return result;
    }

    public async Task<KidOutfitDto> GetOutfitAsync(string tenantId, string childId, KidOccasion occasion, int seed, CancellationToken ct)
    {
        var outfit = KidsCatalog.Outfit(await ItemRowsAsync(tenantId, childId, ct), occasion, seed);
        var pieces = new List<KidItemDto>();
        foreach (var piece in outfit.Pieces)
            pieces.Add(await ToDtoAsync(piece, 0, ct));
        return new KidOutfitDto(occasion, pieces, outfit.MissingSlots, seed);
    }

    public async Task<KidCatalogPageDto> GetCatalogAsync(string tenantId, string childId, KidCategory? category, string? text, string? pageToken, int limit,
        string? language, CancellationToken ct)
    {
        var owned = (await ItemRowsAsync(tenantId, childId, ct)).Where(i => i.Saved).Select(i => i.CatalogProductId).OfType<string>().ToHashSet(StringComparer.Ordinal);
        var wished = (await WishRowsAsync(tenantId, childId, ct)).Where(w => w.Status == KidWishStatus.Open).Select(w => w.ProductId).ToHashSet(StringComparer.Ordinal);
        var brands = await catalog.GetBrandNamesAsync(ct);
        var terms = KidsCatalog.Normalize(text).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        // Newest first only: a child profile never sorts by price.
        var matching = (await catalog.GetProductsAsync(ct))
            .Where(KidsCatalog.IsListable)
            .Where(p => category is null || KidsCatalog.FromProduct(p.Category) == category)
            .Where(p => terms.Length == 0 || terms.All(t => KidsCatalog.Normalize($"{string.Join(' ', p.Name.Values)} {brands.GetValueOrDefault(p.BrandId, p.BrandId)} {p.Series}").Contains(t, StringComparison.Ordinal)))
            .ToList();
        var page = CatalogRules.Page(CatalogRules.Sort(matching, ProductSort.Newest), pageToken, Math.Clamp(limit, 1, 60));
        var lang = Localized.Language(language);
        return new KidCatalogPageDto(page.Items.Select(p => ToKidProduct(p, brands, lang, owned, wished)).ToList(), page.PageToken, page.Total);
    }

    // ── Wish list ───────────────────────────────────────────────────────────────────────────────────────────────────

    public async Task<IReadOnlyList<KidWishDto>> GetWishesAsync(string tenantId, string childId, string? language, CancellationToken ct)
    {
        var brands = await catalog.GetBrandNamesAsync(ct);
        var lang = Localized.Language(language);
        var result = new List<KidWishDto>();
        foreach (var wish in (await WishRowsAsync(tenantId, childId, ct)).OrderByDescending(w => w.CreatedAt))
        {
            var product = await catalog.GetProductAsync(wish.ProductId, ct);
            result.Add(new KidWishDto(wish.ProductId, wish.Status, product is null ? null : ToKidProduct(product, brands, lang, [], [wish.ProductId]), wish.CreatedAt));
        }
        return result;
    }

    public async Task<ServiceResult<KidWishDto>> AddWishAsync(string tenantId, string childId, string productId, string? language, CancellationToken ct)
    {
        if (await ChildAsync(tenantId, childId, ct) is null)
            return ServiceResult.NotFound<KidWishDto>(ErrorCodes.ChildNotFound);
        var product = await catalog.GetProductAsync(productId, ct);
        if (product is null || !KidsCatalog.IsListable(product))
            return ServiceResult.NotFound<KidWishDto>(ErrorCodes.KidProductNotFound);
        var brands = await catalog.GetBrandNamesAsync(ct);
        var lang = Localized.Language(language);
        var existing = await repository.GetAsync<KidWishEntity>(KidWishEntity.GetPk(tenantId), KidWishEntity.GetSk(childId, productId), ct);
        if (existing is { Status: KidWishStatus.Open })
            return ServiceResult.Ok(new KidWishDto(productId, existing.Status, ToKidProduct(product, brands, lang, [], [productId]), existing.CreatedAt));
        if ((await WishRowsAsync(tenantId, childId, ct)).Count(w => w.Status == KidWishStatus.Open) >= Options.MaxWishesPerChild)
            return ServiceResult.Invalid<KidWishDto>(ErrorCodes.KidWishLimitReached);
        var now = Now;
        var wish = new KidWishEntity { TenantId = tenantId, ChildId = childId, ProductId = productId, Status = KidWishStatus.Open, CreatedAt = now, UpdatedAt = now };
        await repository.SaveAsync(wish, ct);
        return ServiceResult.Created(new KidWishDto(productId, wish.Status, ToKidProduct(product, brands, lang, [], [productId]), now));
    }

    public async Task<bool> DeleteWishAsync(string tenantId, string childId, string productId, CancellationToken ct)
    {
        var wish = await repository.GetAsync<KidWishEntity>(KidWishEntity.GetPk(tenantId), KidWishEntity.GetSk(childId, productId), ct);
        if (wish is null)
            return false;
        await repository.DeleteAsync(wish.Pk, wish.Sk, ct);
        return true;
    }

    public async Task<IReadOnlyList<ParentWishDto>> GetParentWishesAsync(string tenantId, CancellationToken ct)
    {
        var children = (await ChildrenAsync(tenantId, ct)).ToDictionary(c => c.Id, StringComparer.Ordinal);
        var result = new List<ParentWishDto>();
        foreach (var wish in (await repository.GetAllAsync<KidWishEntity>(KidWishEntity.GetPk(tenantId), ct))
                     .Where(w => children.ContainsKey(w.ChildId))
                     .OrderBy(w => w.Status).ThenByDescending(w => w.CreatedAt))
        {
            var product = await catalog.GetProductAsync(wish.ProductId, ct);
            result.Add(new ParentWishDto(wish.ChildId, children[wish.ChildId].Name, wish.ProductId, wish.Status,
                product is null ? null : await catalog.ToDtoAsync(product, ct), wish.CreatedAt));
        }
        return result;
    }

    public async Task<ServiceResult<ParentWishDto>> SetWishStatusAsync(string tenantId, string childId, string productId, KidWishStatus status, CancellationToken ct)
    {
        var child = await ChildAsync(tenantId, childId, ct);
        var wish = await repository.GetAsync<KidWishEntity>(KidWishEntity.GetPk(tenantId), KidWishEntity.GetSk(childId, productId), ct);
        if (child is null || wish is null)
            return ServiceResult.NotFound<ParentWishDto>(ErrorCodes.KidWishNotFound);
        wish.Status = status;
        wish.UpdatedAt = Now;
        await repository.SaveAsync(wish, ct);
        var product = await catalog.GetProductAsync(productId, ct);
        return ServiceResult.Ok(new ParentWishDto(childId, child.Name, productId, status, product is null ? null : await catalog.ToDtoAsync(product, ct), wish.CreatedAt));
    }

    // ── Friends and hearts ──────────────────────────────────────────────────────────────────────────────────────────

    public async Task<ServiceResult<FriendCodeDto>> CreateFriendCodeAsync(string tenantId, string childId, CancellationToken ct)
    {
        var child = await ChildAsync(tenantId, childId, ct);
        if (child is null)
            return ServiceResult.NotFound<FriendCodeDto>(ErrorCodes.ChildNotFound);
        var now = Now;
        var entry = new KidFriendCodeEntity
        {
            Code = NewCode(), TenantId = tenantId, ChildId = childId, ExpiresAt = now.AddDays(Math.Clamp(Options.FriendCodeDays, 1, 30)),
        };
        var previous = child.FriendCode;
        child.FriendCode = entry.Code;
        child.UpdatedAt = now;
        child.Version++;
        if (!(await repository.TransactWriteAsync([TransactWriteOperation.Create(entry), TransactWriteOperation.PutExisting(child)], ct)).Applied)
            return ServiceResult.Conflict<FriendCodeDto>(null, ErrorCodes.VersionConflict);
        if (previous is not null)
            await repository.DeleteAsync(KidFriendCodeEntity.GetPk(), KidFriendCodeEntity.GetSk(previous), ct);
        return ServiceResult.Created(new FriendCodeDto(Format(entry.Code), entry.ExpiresAt));
    }

    public async Task<ServiceResult<KidFriendDto>> AcceptFriendCodeAsync(string tenantId, string childId, string code, CancellationToken ct)
    {
        var child = await ChildAsync(tenantId, childId, ct);
        if (child is null)
            return ServiceResult.NotFound<KidFriendDto>(ErrorCodes.ChildNotFound);
        var normalized = NormalizeCode(code);
        var entry = normalized is null ? null : await repository.GetAsync<KidFriendCodeEntity>(KidFriendCodeEntity.GetPk(), KidFriendCodeEntity.GetSk(normalized), ct);
        var now = Now;
        if (entry is null || entry.ExpiresAt <= now)
            return ServiceResult.Invalid<KidFriendDto>(ErrorCodes.FriendCodeInvalid);
        if (entry.TenantId == tenantId)
            return ServiceResult.Invalid<KidFriendDto>(ErrorCodes.FriendCodeOwnChild);
        var other = await ChildAsync(entry.TenantId, entry.ChildId, ct);
        if (other is null)
            return ServiceResult.Invalid<KidFriendDto>(ErrorCodes.FriendCodeInvalid);

        var mine = await FriendRowsAsync(tenantId, childId, ct);
        if (mine.Any(f => f.FriendTenantId == entry.TenantId && f.FriendChildId == entry.ChildId))
            return ServiceResult.Conflict<KidFriendDto>(null, ErrorCodes.AlreadyFriends);
        var theirs = await FriendRowsAsync(entry.TenantId, entry.ChildId, ct);
        if (mine.Count >= Options.MaxFriendsPerChild || theirs.Count >= Options.MaxFriendsPerChild)
            return ServiceResult.Invalid<KidFriendDto>(ErrorCodes.KidFriendLimitReached);

        var friendshipId = Ulid.New(now);
        var row = new KidFriendEntity { TenantId = tenantId, ChildId = childId, FriendshipId = friendshipId, FriendTenantId = entry.TenantId, FriendChildId = entry.ChildId, CreatedAt = now };
        var twin = new KidFriendEntity { TenantId = entry.TenantId, ChildId = entry.ChildId, FriendshipId = friendshipId, FriendTenantId = tenantId, FriendChildId = childId, CreatedAt = now };
        other.FriendCode = null;
        other.UpdatedAt = now;
        other.Version++;
        // The code is used once: both rows and the code's removal in one transaction.
        var applied = await repository.TransactWriteAsync(
        [
            TransactWriteOperation.Create(row),
            TransactWriteOperation.Create(twin),
            TransactWriteOperation.DeleteExisting(entry.Pk, entry.Sk),
            TransactWriteOperation.PutExisting(other),
        ], ct);
        if (!applied.Applied)
            return ServiceResult.Invalid<KidFriendDto>(ErrorCodes.FriendCodeInvalid);
        logger.LogInformation("Kids friendship {FriendshipId} between tenants {TenantId} and {OtherTenantId}", friendshipId, tenantId, entry.TenantId);
        return ServiceResult.Created(new KidFriendDto(friendshipId, other.Name, other.Avatar, now));
    }

    public async Task<IReadOnlyList<KidFriendDto>> GetFriendsAsync(string tenantId, string childId, CancellationToken ct)
    {
        var result = new List<KidFriendDto>();
        foreach (var row in (await FriendRowsAsync(tenantId, childId, ct)).OrderBy(f => f.CreatedAt))
        {
            if (await ChildAsync(row.FriendTenantId, row.FriendChildId, ct) is { } friend)
                result.Add(new KidFriendDto(row.FriendshipId, friend.Name, friend.Avatar, row.CreatedAt));
        }
        return result;
    }

    public async Task<bool> RemoveFriendAsync(string tenantId, string childId, string friendshipId, CancellationToken ct)
    {
        var row = await repository.GetAsync<KidFriendEntity>(KidFriendEntity.GetPk(tenantId), KidFriendEntity.GetSk(childId, friendshipId), ct);
        if (row is null)
            return false;
        await KidsCrossTenant.RemoveFriendshipAsync(repository, row, ct);
        return true;
    }

    public async Task<KidFriendShelfDto?> GetFriendShelfAsync(string tenantId, string childId, string friendshipId, CancellationToken ct)
    {
        var row = await repository.GetAsync<KidFriendEntity>(KidFriendEntity.GetPk(tenantId), KidFriendEntity.GetSk(childId, friendshipId), ct);
        var friend = row is null ? null : await ChildAsync(row.FriendTenantId, row.FriendChildId, ct);
        if (row is null || friend is null)
            return null;
        var dto = new KidFriendDto(friendshipId, friend.Name, friend.Avatar, row.CreatedAt);
        if (!friend.SharingEnabled)
            return new KidFriendShelfDto(dto, false, []);

        var hearts = await repository.GetAllAsync<KidHeartEntity>(KidHeartEntity.GetPk(friend.TenantId), KidHeartEntity.ChildPrefix(friend.Id), SkOperator.BeginsWith, ct);
        var items = new List<KidSharedItemDto>();
        foreach (var item in (await ItemRowsAsync(friend.TenantId, friend.Id, ct)).Where(IsVisibleToFriends).OrderByDescending(i => i.CreatedAt))
        {
            var mine = hearts.Where(h => h.ItemId == item.Id).ToList();
            items.Add(await ToSharedAsync(item, mine.Count, mine.Any(h => h.FriendshipId == friendshipId), ct));
        }
        return new KidFriendShelfDto(dto, true, items);
    }

    public async Task<ServiceResult<KidSharedItemDto>> SetHeartAsync(string tenantId, string childId, string friendshipId, string itemId, bool hearted, CancellationToken ct)
    {
        var row = await repository.GetAsync<KidFriendEntity>(KidFriendEntity.GetPk(tenantId), KidFriendEntity.GetSk(childId, friendshipId), ct);
        var friend = row is null ? null : await ChildAsync(row.FriendTenantId, row.FriendChildId, ct);
        if (row is null || friend is null)
            return ServiceResult.NotFound<KidSharedItemDto>(ErrorCodes.KidFriendNotFound);
        var item = await ItemAsync(friend.TenantId, friend.Id, itemId, ct);
        if (item is null || !friend.SharingEnabled || !IsVisibleToFriends(item))
            return ServiceResult.NotFound<KidSharedItemDto>(ErrorCodes.NotShared);

        var heart = new KidHeartEntity { TenantId = friend.TenantId, ChildId = friend.Id, ItemId = itemId, FriendshipId = friendshipId, CreatedAt = Now };
        if (hearted)
            await repository.SaveAsync(heart, ct);
        else
            await repository.DeleteAsync(heart.Pk, heart.Sk, ct);
        var count = (await repository.GetAllAsync<KidHeartEntity>(KidHeartEntity.GetPk(friend.TenantId), KidHeartEntity.ItemPrefix(friend.Id, itemId), SkOperator.BeginsWith, ct)).Count;
        return ServiceResult.Ok(await ToSharedAsync(item, count, hearted, ct));
    }

    // ── Admin ───────────────────────────────────────────────────────────────────────────────────────────────────────

    public Task<IReadOnlyList<AdminChildDto>> AdminAsync(string tenantId, CancellationToken ct) => KidsAdmin.ChildrenAsync(repository, tenantId, Today, ct);

    // ── Helpers ─────────────────────────────────────────────────────────────────────────────────────────────────────

    private static bool IsVisibleToFriends(KidItemEntity item) => item.Saved && item.Shared && KidsCatalog.IsShareable(item.Category);

    private static bool IsPin(string? pin) => KidsCatalog.IsPin(pin);

    private Task<KidsParentEntity?> ParentAsync(string tenantId, CancellationToken ct) =>
        repository.GetAsync<KidsParentEntity>(KidsParentEntity.GetPk(tenantId), KidsParentEntity.Key, ct);

    private async Task SaveParentAsync(KidsParentEntity parent, CancellationToken ct)
    {
        parent.UpdatedAt = Now;
        parent.Version++;
        await repository.SaveAsync(parent, ct);
    }

    private Task<List<ChildProfileEntity>> ChildrenAsync(string tenantId, CancellationToken ct) =>
        repository.GetAllAsync<ChildProfileEntity>(ChildProfileEntity.GetPk(tenantId), ct);

    private Task<ChildProfileEntity?> ChildAsync(string tenantId, string childId, CancellationToken ct) =>
        repository.GetAsync<ChildProfileEntity>(ChildProfileEntity.GetPk(tenantId), ChildProfileEntity.GetSk(childId), ct);

    private Task<KidItemEntity?> ItemAsync(string tenantId, string childId, string itemId, CancellationToken ct) =>
        repository.GetAsync<KidItemEntity>(KidItemEntity.GetPk(tenantId), KidItemEntity.GetSk(childId, itemId), ct);

    private Task<List<KidItemEntity>> ItemRowsAsync(string tenantId, string childId, CancellationToken ct) =>
        repository.GetAllAsync<KidItemEntity>(KidItemEntity.GetPk(tenantId), KidItemEntity.ChildPrefix(childId), SkOperator.BeginsWith, ct);

    private Task<List<KidWishEntity>> WishRowsAsync(string tenantId, string childId, CancellationToken ct) =>
        repository.GetAllAsync<KidWishEntity>(KidWishEntity.GetPk(tenantId), KidWishEntity.ChildPrefix(childId), SkOperator.BeginsWith, ct);

    private Task<List<KidFriendEntity>> FriendRowsAsync(string tenantId, string childId, CancellationToken ct) =>
        repository.GetAllAsync<KidFriendEntity>(KidFriendEntity.GetPk(tenantId), KidFriendEntity.ChildPrefix(childId), SkOperator.BeginsWith, ct);

    private async Task<Dictionary<string, int>> HeartCountsAsync(string tenantId, string childId, CancellationToken ct) =>
        (await repository.GetAllAsync<KidHeartEntity>(KidHeartEntity.GetPk(tenantId), KidHeartEntity.ChildPrefix(childId), SkOperator.BeginsWith, ct))
            .GroupBy(h => h.ItemId, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.Count(), StringComparer.Ordinal);

    private async Task DeleteHeartsAsync(string tenantId, string childId, string itemId, CancellationToken ct)
    {
        var keys = (await repository.GetAllAsync<KidHeartEntity>(KidHeartEntity.GetPk(tenantId), KidHeartEntity.ItemPrefix(childId, itemId), SkOperator.BeginsWith, ct))
            .Select(h => (h.Pk, h.Sk)).ToList();
        if (keys.Count > 0)
            await repository.BatchDeleteKeysAsync(keys, ct);
    }

    private async Task<ChildCountsDto> CountsAsync(ChildProfileEntity child, CancellationToken ct)
    {
        var items = (await ItemRowsAsync(child.TenantId, child.Id, ct)).Where(i => i.Saved).ToList();
        var wishes = (await WishRowsAsync(child.TenantId, child.Id, ct)).Count(w => w.Status == KidWishStatus.Open);
        var friends = (await FriendRowsAsync(child.TenantId, child.Id, ct)).Count;
        return new ChildCountsDto(items.Count, items.Count(i => KidsCatalog.IsCollection(i.Category)), wishes, friends);
    }

    private async Task<ChildProfileDto> ToDtoAsync(ChildProfileEntity child, CancellationToken ct) =>
        new(child.Id, child.Name, child.BirthYear, KidsCatalog.AgeOf(child.BirthYear, Today), child.Avatar, child.SharingEnabled,
            await CountsAsync(child, ct), child.Version, child.CreatedAt);

    private async Task<string?> ImageUrlAsync(KidItemEntity item, CancellationToken ct)
    {
        if (item.ImageKey is { } key && StorageKeys.BelongsToTenant(key, item.TenantId))
            return await storage.CreateReadUrlAsync(key, TimeSpan.FromSeconds(photoOptions.CurrentValue.ReadUrlTtlSeconds), ct);
        return item.ImageUrl;
    }

    private async Task<KidItemDto> ToDtoAsync(KidItemEntity item, int hearts, CancellationToken ct) =>
        new(item.Id, item.ChildId, item.Status, item.Saved, item.Category, item.Subtype, item.Occasions, item.Name, item.Brand, item.Series, item.Colors,
            item.AgeMin, item.CatalogProductId, await ImageUrlAsync(item, ct), item.Shared, item.Shared ? hearts : 0, item.FlaggedFields, item.Failure,
            item.JobId, item.Version, item.CreatedAt, item.UpdatedAt);

    private async Task<KidSharedItemDto> ToSharedAsync(KidItemEntity item, int hearts, bool heartedByMe, CancellationToken ct) =>
        new(item.Id, item.Category, item.Subtype, item.Name, item.Brand, item.Series, await ImageUrlAsync(item, ct), hearts, heartedByMe);

    private static KidProductDto ToKidProduct(CatalogProductEntity p, IReadOnlyDictionary<string, string> brands, string language,
        HashSet<string> owned, HashSet<string> wished) =>
        new(p.Id, p.BrandId, brands.GetValueOrDefault(p.BrandId, p.BrandId), Localized.Resolve(p.Name, language) ?? p.Id,
            KidsCatalog.FromProduct(p.Category) ?? KidCategory.Clothing, p.Series, p.AgeMin, p.Images, owned.Contains(p.Id), wished.Contains(p.Id));

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static string NewCode() => string.Create(8, 0, (span, _) =>
    {
        for (var i = 0; i < span.Length; i++)
            span[i] = CodeAlphabet[RandomNumberGenerator.GetInt32(CodeAlphabet.Length)];
    });

    /// <summary>Shown as "DFN4-K7QX"; entered with or without the dash, any case.</summary>
    public static string Format(string code) => $"{code[..4]}-{code[4..]}";

    public static string? NormalizeCode(string? code)
    {
        if (string.IsNullOrWhiteSpace(code))
            return null;
        var cleaned = new string(code.Where(char.IsLetterOrDigit).Select(char.ToUpperInvariant).ToArray());
        return cleaned.Length == 8 && cleaned.All(CodeAlphabet.Contains) ? cleaned : null;
    }
}
