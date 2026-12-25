using Domain.Domain;
using Domain.Enum;

namespace Domain.Services;

// Çocuk dolabı (request 2026-12-23 §1, docs/api/kids.md). The wire never carries a price on the child side: KidItemDto,
// KidProductDto, KidWishDto and everything a friend sees have no price field at all. Only the parent's wish list
// (ParentWishDto) carries the catalog ProductDto.

public sealed record ChildCountsDto(int Items, int Collection, int OpenWishes, int Friends);

public sealed record ChildProfileDto(
    string Id, string Name, int BirthYear, int Age, string Avatar, bool SharingEnabled, ChildCountsDto Counts, int Version, DateTime CreatedAt);

/// <summary>GET v1/tenant/kids: the feature state and the parent's child profiles.</summary>
public sealed record KidsStateDto(
    bool Enabled, bool RecognitionEnabled, bool HasPin, int MinAge, int MaxAge, string ConsentTextVersion, int MaxProfiles,
    IReadOnlyList<ChildProfileDto> Profiles);

/// <param name="Pin">4 digits; required for the first profile (it ends child mode), ignored afterwards.</param>
/// <param name="ConfirmParent">"Bu çocuğun ebeveyni ya da yasal velisiyim ve aydınlatma metnini okudum." [HUKUK ONAYI]</param>
public sealed record CreateChildCommand(string Name, int BirthYear, string Avatar, string? Pin, bool ConfirmParent, string? ConsentTextVersion);

public sealed record UpdateChildCommand(string? Name, string? Avatar, bool? SharingEnabled, int? BaseVersion = null);

public sealed record PinCommand(string Pin);

public sealed record ChangePinCommand(string CurrentPin, string NewPin);

public enum PinCheck { Ok, Incorrect, Locked, NotSet }

public sealed record PinResult(PinCheck Outcome, int AttemptsLeft = 0, DateTime? LockedUntil = null);

public sealed record KidItemDto(
    string Id, string ChildId, KidItemStatus Status, bool Saved, KidCategory? Category, string? Subtype, IReadOnlyList<KidOccasion> Occasions,
    string? Name, string? Brand, string? Series, IReadOnlyList<string> Colors, int? AgeMin, string? CatalogProductId, string? ImageUrl,
    bool Shared, int Hearts, IReadOnlyList<string> FlaggedFields, JobFailure? Failure, string? JobId, int Version, DateTime CreatedAt, DateTime UpdatedAt);

/// <param name="UploadId">From POST v1/tenant/item/upload-url; it becomes the item's id. A photo of the ITEM only.</param>
/// <param name="Manual">true = no recognition: the photo is kept and the form opens empty (no AI).</param>
public sealed record StartKidItemCommand(string UploadId, string? RequestId = null, bool Manual = false);

public sealed record SaveKidItemCommand(
    KidCategory? Category, string? Subtype, IReadOnlyList<KidOccasion>? Occasions, string? Name, string? Brand, string? Series,
    IReadOnlyList<string>? Colors, int? AgeMin, bool? Shared, int? BaseVersion = null);

public sealed record AddKidCatalogItemCommand(string ProductId, bool? Shared = null, IReadOnlyList<KidOccasion>? Occasions = null);

/// <summary>A catalog product as a child profile sees it: no price, no price band, no affiliate link.</summary>
public sealed record KidProductDto(
    string Id, string BrandId, string BrandName, string Name, KidCategory Category, string? Series, int? AgeMin, IReadOnlyList<string> Images,
    bool Owned, bool Wished);

public sealed record KidCatalogPageDto(IReadOnlyList<KidProductDto> Items, string? PageToken, int Total);

public sealed record KidMissingPieceDto(string ProductId, string Name, string? ImageUrl, bool Wished);

public sealed record KidShelfDto(
    string Id, string? Brand, string? Series, KidCategory Category, IReadOnlyList<KidItemDto> Owned, IReadOnlyList<KidMissingPieceDto> Missing,
    int OwnedCount, int TotalCount);

public sealed record KidOutfitDto(KidOccasion Occasion, IReadOnlyList<KidItemDto> Pieces, IReadOnlyList<string> MissingSlots, int Seed);

public sealed record KidWishDto(string ProductId, KidWishStatus Status, KidProductDto? Product, DateTime CreatedAt);

/// <summary>The parent's view of a wish: the catalog product with its price and "Satın al" (parent only).</summary>
public sealed record ParentWishDto(string ChildId, string ChildName, string ProductId, KidWishStatus Status, ProductDto? Product, DateTime CreatedAt);

public sealed record WishStatusCommand(KidWishStatus Status);

public sealed record KidFriendDto(string FriendshipId, string Name, string Avatar, DateTime Since);

public sealed record FriendCodeDto(string Code, DateTime ExpiresAt);

public sealed record FriendCodeCommand(string Code);

public sealed record KidSharedItemDto(
    string Id, KidCategory? Category, string? Subtype, string? Name, string? Brand, string? Series, string? ImageUrl, int Hearts, bool HeartedByMe);

public sealed record KidFriendShelfDto(KidFriendDto Friend, bool SharingEnabled, IReadOnlyList<KidSharedItemDto> Items);

/// <summary>Admin user detail: a child profile as counts only — no name, no photo.</summary>
public sealed record AdminChildDto(string Id, int Age, string Avatar, bool SharingEnabled, int Items, int Collection, int OpenWishes, int Friends, DateTime CreatedAt);

public interface IKidsService
{
    // Profiles (parent)
    Task<KidsStateDto> GetStateAsync(string tenantId, CancellationToken ct);
    Task<ServiceResult<ChildProfileDto>> CreateAsync(string tenantId, CreateChildCommand command, CancellationToken ct);
    Task<ChildProfileDto?> GetAsync(string tenantId, string childId, CancellationToken ct);
    Task<ServiceResult<ChildProfileDto>> UpdateAsync(string tenantId, string childId, UpdateChildCommand command, CancellationToken ct);
    Task<bool> DeleteAsync(string tenantId, string childId, CancellationToken ct);
    Task<bool> ExistsAsync(string tenantId, string childId, CancellationToken ct);

    // Parent PIN (ends child mode)
    Task<PinResult> VerifyPinAsync(string tenantId, string pin, CancellationToken ct);
    Task<PinResult> ChangePinAsync(string tenantId, ChangePinCommand command, CancellationToken ct);

    // Closet
    Task<IReadOnlyList<KidItemDto>> GetItemsAsync(string tenantId, string childId, CancellationToken ct);
    Task<KidItemDto?> GetItemAsync(string tenantId, string childId, string itemId, CancellationToken ct);
    Task<ServiceResult<KidItemDto>> StartItemAsync(string tenantId, string childId, StartKidItemCommand command, string? requestLanguage, CancellationToken ct);
    Task<ServiceResult<KidItemDto>> AddFromCatalogAsync(string tenantId, string childId, AddKidCatalogItemCommand command, CancellationToken ct);
    Task<ServiceResult<KidItemDto>> SaveItemAsync(string tenantId, string childId, string itemId, SaveKidItemCommand command, CancellationToken ct);
    Task<bool> DeleteItemAsync(string tenantId, string childId, string itemId, CancellationToken ct);

    // Koleksiyonum, Kombinim, catalog
    Task<IReadOnlyList<KidShelfDto>> GetShelvesAsync(string tenantId, string childId, string? language, CancellationToken ct);
    Task<KidOutfitDto> GetOutfitAsync(string tenantId, string childId, KidOccasion occasion, int seed, CancellationToken ct);
    Task<KidCatalogPageDto> GetCatalogAsync(string tenantId, string childId, KidCategory? category, string? text, string? pageToken, int limit, string? language, CancellationToken ct);

    // Wish list (child adds; the parent buys)
    Task<IReadOnlyList<KidWishDto>> GetWishesAsync(string tenantId, string childId, string? language, CancellationToken ct);
    Task<ServiceResult<KidWishDto>> AddWishAsync(string tenantId, string childId, string productId, string? language, CancellationToken ct);
    Task<bool> DeleteWishAsync(string tenantId, string childId, string productId, CancellationToken ct);
    Task<IReadOnlyList<ParentWishDto>> GetParentWishesAsync(string tenantId, CancellationToken ct);
    Task<ServiceResult<ParentWishDto>> SetWishStatusAsync(string tenantId, string childId, string productId, KidWishStatus status, CancellationToken ct);

    // Friends (both parents approve) and hearts
    Task<ServiceResult<FriendCodeDto>> CreateFriendCodeAsync(string tenantId, string childId, CancellationToken ct);
    Task<ServiceResult<KidFriendDto>> AcceptFriendCodeAsync(string tenantId, string childId, string code, CancellationToken ct);
    Task<IReadOnlyList<KidFriendDto>> GetFriendsAsync(string tenantId, string childId, CancellationToken ct);
    Task<bool> RemoveFriendAsync(string tenantId, string childId, string friendshipId, CancellationToken ct);
    Task<KidFriendShelfDto?> GetFriendShelfAsync(string tenantId, string childId, string friendshipId, CancellationToken ct);
    Task<ServiceResult<KidSharedItemDto>> SetHeartAsync(string tenantId, string childId, string friendshipId, string itemId, bool hearted, CancellationToken ct);

    // Admin (account deletion: KidsCrossTenant, called by ICrossTenantCleanup)
    Task<IReadOnlyList<AdminChildDto>> AdminAsync(string tenantId, CancellationToken ct);
}
