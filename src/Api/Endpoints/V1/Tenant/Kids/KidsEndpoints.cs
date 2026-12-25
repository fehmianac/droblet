using Api.Contracts;
using Api.Infrastructure.Contract;
using Api.Infrastructure.Extensions;
using Domain.Constant;
using Domain.Context;
using Domain.Enum;
using Domain.Services;
using FluentValidation;
using Microsoft.AspNetCore.Mvc;

namespace Api.Endpoints.V1.Tenant.Kids;

// Çocuk dolabı (request 2026-12-23 §1, docs/api/kids.md). Parent routes carry .ParentOnly() (403 parent_only in child mode);
// the child-mode guard (ChildModeGuard) closes everything else to a request with X-Droblet-Child.

public class CreateChildCommandValidator : AbstractValidator<CreateChildCommand>
{
    public CreateChildCommandValidator()
    {
        RuleFor(x => x.Name).NotEmpty().WithErrorCode("name_required").MaximumLength(KidsCatalog.MaxChildName).WithErrorCode("name_too_long");
        RuleFor(x => x.BirthYear).InclusiveBetween(1990, 2100).WithErrorCode("birth_year_invalid");
        RuleFor(x => x.Avatar).Must(a => KidsCatalog.Avatars.Contains(a)).WithErrorCode("avatar_invalid");
        RuleFor(x => x.Pin).Must(p => p is null || KidsCatalog.IsPin(p)).WithErrorCode("pin_invalid");
    }
}

public class UpdateChildCommandValidator : AbstractValidator<UpdateChildCommand>
{
    public UpdateChildCommandValidator()
    {
        RuleFor(x => x.Name).MaximumLength(KidsCatalog.MaxChildName).WithErrorCode("name_too_long");
        RuleFor(x => x.Avatar).Must(a => a is null || KidsCatalog.Avatars.Contains(a)).WithErrorCode("avatar_invalid");
    }
}

public class ChangePinCommandValidator : AbstractValidator<ChangePinCommand>
{
    public ChangePinCommandValidator()
    {
        RuleFor(x => x.NewPin).Must(KidsCatalog.IsPin).WithErrorCode("pin_invalid");
    }
}

public class StartKidItemCommandValidator : AbstractValidator<StartKidItemCommand>
{
    public StartKidItemCommandValidator()
    {
        RuleFor(x => x.UploadId).NotEmpty().WithErrorCode("upload_id_required").MaximumLength(64).WithErrorCode("upload_id_invalid");
        RuleFor(x => x.RequestId).MaximumLength(64).WithErrorCode("request_id_invalid");
    }
}

public class SaveKidItemCommandValidator : AbstractValidator<SaveKidItemCommand>
{
    public SaveKidItemCommandValidator()
    {
        RuleFor(x => x.Category).NotNull().WithErrorCode("category_required").IsInEnum().WithErrorCode("category_invalid");
        RuleFor(x => x).Must(x => !string.IsNullOrWhiteSpace(x.Name) || !string.IsNullOrWhiteSpace(x.Brand)).WithErrorCode("name_required");
        RuleFor(x => x.Name).MaximumLength(KidsCatalog.MaxName).WithErrorCode("name_too_long");
        RuleFor(x => x.Brand).MaximumLength(KidsCatalog.MaxBrand).WithErrorCode("brand_too_long");
        RuleFor(x => x.Series).MaximumLength(KidsCatalog.MaxSeries).WithErrorCode("series_too_long");
        RuleFor(x => x).Must(x => KidsCatalog.IsSubtype(x.Category, string.IsNullOrWhiteSpace(x.Subtype) ? null : x.Subtype.Trim())).WithErrorCode("subtype_invalid");
        RuleFor(x => x.Occasions).Must(o => o is null || o.All(System.Enum.IsDefined)).WithErrorCode("occasion_invalid");
        RuleFor(x => x.Colors).Must(c => c is null || c.Count <= KidsCatalog.MaxColors).WithErrorCode("colors_invalid");
        RuleFor(x => x.AgeMin).InclusiveBetween(0, 17).When(x => x.AgeMin is not null).WithErrorCode("age_min_invalid");
        // Kids cosmetics: only products made for children, with the maker's age (request 2026-12-23 §10).
        RuleFor(x => x.AgeMin).NotNull().When(x => x.Category == KidCategory.Cosmetics).WithErrorCode("age_min_required");
        RuleFor(x => x.BaseVersion).GreaterThan(0).When(x => x.BaseVersion is not null).WithErrorCode("base_version_invalid");
    }
}

public class FriendCodeCommandValidator : AbstractValidator<FriendCodeCommand>
{
    public FriendCodeCommandValidator()
    {
        RuleFor(x => x.Code).NotEmpty().WithErrorCode("code_required").MaximumLength(20).WithErrorCode("friend_code_invalid");
    }
}

public sealed record AddWishRequest(string ProductId);

internal static class KidsHttp
{
    public const string Tag = "Tenant Kids";

    public static async Task<IResult?> ValidateAsync<T>(IValidator<T> validator, T request, CancellationToken ct)
    {
        var validation = await validator.ValidateAsync(request, ct);
        return validation.IsValid ? null : Results.BadRequest(validation.Errors.ToProblemDetails());
    }

    public static IResult Pin(PinResult result) => result.Outcome switch
    {
        PinCheck.Ok => Results.NoContent(),
        PinCheck.NotSet => ApiResults.Problem(StatusCodes.Status404NotFound, ErrorCodes.PinRequired),
        PinCheck.Locked => TeenGuard.Problem(StatusCodes.Status429TooManyRequests, ErrorCodes.PinLocked, "lockedUntil", result.LockedUntil),
        _ => TeenGuard.Problem(StatusCodes.Status403Forbidden, ErrorCodes.PinIncorrect, "attemptsLeft", result.AttemptsLeft),
    };
}

// ── Profiles (parent) ─────────────────────────────────────────────────────────────────────────────────────────────────

public class GetState : IEndpoint
{
    private static async Task<IResult> Handler([FromServices] IApiContext apiContext, [FromServices] IKidsService kids, CancellationToken ct) =>
        Results.Ok(await kids.GetStateAsync(apiContext.TenantId, ct));

    public RouteHandlerBuilder MapEndpoint(IEndpointRouteBuilder endpoints) =>
        endpoints.MapGet("v1/tenant/kids", Handler)
            .Produces<KidsStateDto>(StatusCodes.Status200OK)
            .ParentOnly()
            .Tenant(KidsHttp.Tag, "Kids closet state and child profiles",
                "Kids:Enabled, whether the parent PIN is set, the [HUKUK ONAYI] placeholder age range and parent-text version, and the child profiles with counts. Parent only.");
}

public class CreateChild : IEndpoint
{
    private static async Task<IResult> Handler([FromBody] CreateChildCommand request, [FromServices] IApiContext apiContext, [FromServices] IKidsService kids,
        [FromServices] IValidator<CreateChildCommand> validator, CancellationToken ct) =>
        await KidsHttp.ValidateAsync(validator, request, ct) ?? (await kids.CreateAsync(apiContext.TenantId, request, ct)).ToHttp("/v1/tenant/kids");

    public RouteHandlerBuilder MapEndpoint(IEndpointRouteBuilder endpoints) =>
        endpoints.MapPost("v1/tenant/kids", Handler)
            .Produces<ChildProfileDto>(StatusCodes.Status201Created)
            .Problems(StatusCodes.Status409Conflict, StatusCodes.Status422UnprocessableEntity)
            .Validated()
            .ParentOnly()
            .Tenant(KidsHttp.Tag, "Open a child profile",
                "The parent opens the profile: name (nickname), birth year, an illustrated avatar (never a photo), the parent PIN (4 digits, first profile only) and the parent declaration (confirmParent + consentTextVersion, [HUKUK ONAYI] draft). 422 kids_not_available, parent_confirmation_required, child_age_out_of_range, child_profile_limit_reached, pin_required; 409 consent_version_outdated.");
}

public class GetChild : IEndpoint
{
    private static async Task<IResult> Handler([FromRoute] string childId, [FromServices] IApiContext apiContext, [FromServices] IKidsService kids, CancellationToken ct) =>
        await kids.GetAsync(apiContext.TenantId, childId, ct) is { } child ? Results.Ok(child) : Results.NotFound();

    public RouteHandlerBuilder MapEndpoint(IEndpointRouteBuilder endpoints) =>
        endpoints.MapGet("v1/tenant/kids/{childId}", Handler)
            .Produces<ChildProfileDto>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status404NotFound)
            .Tenant(KidsHttp.Tag, "Child profile", "One child profile with counts (child mode reads its own).");
}

public class UpdateChild : IEndpoint
{
    private static async Task<IResult> Handler([FromRoute] string childId, [FromBody] UpdateChildCommand request, [FromServices] IApiContext apiContext,
        [FromServices] IKidsService kids, [FromServices] IValidator<UpdateChildCommand> validator, CancellationToken ct) =>
        await KidsHttp.ValidateAsync(validator, request, ct) ?? (await kids.UpdateAsync(apiContext.TenantId, childId, request, ct)).ToHttp();

    public RouteHandlerBuilder MapEndpoint(IEndpointRouteBuilder endpoints) =>
        endpoints.MapPut("v1/tenant/kids/{childId}", Handler)
            .Produces<ChildProfileDto>(StatusCodes.Status200OK)
            .Problems(StatusCodes.Status404NotFound, StatusCodes.Status409Conflict)
            .Validated()
            .ParentOnly()
            .Tenant(KidsHttp.Tag, "Update a child profile", "name, avatar and sharingEnabled (the parent's switch for showing shared pieces to approved friends). Parent only.");
}

public class DeleteChild : IEndpoint
{
    private static async Task<IResult> Handler([FromRoute] string childId, [FromServices] IApiContext apiContext, [FromServices] IKidsService kids, CancellationToken ct) =>
        await kids.DeleteAsync(apiContext.TenantId, childId, ct) ? Results.NoContent() : Results.NotFound();

    public RouteHandlerBuilder MapEndpoint(IEndpointRouteBuilder endpoints) =>
        endpoints.MapDelete("v1/tenant/kids/{childId}", Handler)
            .Produces(StatusCodes.Status204NoContent)
            .Produces(StatusCodes.Status404NotFound)
            .ParentOnly()
            .Tenant(KidsHttp.Tag, "Delete a child profile", "The closet and its photos, wishes, friendships (both sides), hearts and the open friend code go. Parent only.");
}

public class VerifyPin : IEndpoint
{
    private static async Task<IResult> Handler([FromBody] PinCommand request, [FromServices] IApiContext apiContext, [FromServices] IKidsService kids, CancellationToken ct) =>
        KidsHttp.Pin(await kids.VerifyPinAsync(apiContext.TenantId, request.Pin ?? "", ct));

    public RouteHandlerBuilder MapEndpoint(IEndpointRouteBuilder endpoints) =>
        endpoints.MapPost("v1/tenant/kids/pin/verify", Handler)
            .Produces(StatusCodes.Status204NoContent)
            .Problems(StatusCodes.Status403Forbidden, StatusCodes.Status404NotFound, StatusCodes.Status429TooManyRequests)
            .Tenant(KidsHttp.Tag, "Check the parent PIN",
                "Ends child mode in the app. 204 = right; 403 pin_incorrect with attemptsLeft; 429 pin_locked with lockedUntil (Kids:PinMaxAttempts wrong PINs → Kids:PinLockMinutes); 404 pin_required when no PIN is set.");
}

public class ChangePin : IEndpoint
{
    private static async Task<IResult> Handler([FromBody] ChangePinCommand request, [FromServices] IApiContext apiContext, [FromServices] IKidsService kids,
        [FromServices] IValidator<ChangePinCommand> validator, CancellationToken ct) =>
        await KidsHttp.ValidateAsync(validator, request, ct) ?? KidsHttp.Pin(await kids.ChangePinAsync(apiContext.TenantId, request, ct));

    public RouteHandlerBuilder MapEndpoint(IEndpointRouteBuilder endpoints) =>
        endpoints.MapPut("v1/tenant/kids/pin", Handler)
            .Produces(StatusCodes.Status204NoContent)
            .Problems(StatusCodes.Status403Forbidden, StatusCodes.Status404NotFound, StatusCodes.Status429TooManyRequests)
            .Validated()
            .ParentOnly()
            .Tenant(KidsHttp.Tag, "Change the parent PIN", "currentPin + newPin (4 digits). Same answers as the PIN check. Parent only.");
}

// ── Closet ────────────────────────────────────────────────────────────────────────────────────────────────────────────

public class GetItems : IEndpoint
{
    private static async Task<IResult> Handler([FromRoute] string childId, [FromServices] IApiContext apiContext, [FromServices] IKidsService kids, CancellationToken ct) =>
        await kids.ExistsAsync(apiContext.TenantId, childId, ct) ? Results.Ok(await kids.GetItemsAsync(apiContext.TenantId, childId, ct)) : Results.NotFound();

    public RouteHandlerBuilder MapEndpoint(IEndpointRouteBuilder endpoints) =>
        endpoints.MapGet("v1/tenant/kids/{childId}/item", Handler)
            .Produces<IReadOnlyList<KidItemDto>>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status404NotFound)
            .Tenant(KidsHttp.Tag, "Child closet", "The saved pieces, newest first, with hearts on shared pieces. No price field.");
}

public class GetItem : IEndpoint
{
    private static async Task<IResult> Handler([FromRoute] string childId, [FromRoute] string id, [FromServices] IApiContext apiContext, [FromServices] IKidsService kids, CancellationToken ct) =>
        await kids.GetItemAsync(apiContext.TenantId, childId, id, ct) is { } item ? Results.Ok(item) : Results.NotFound();

    public RouteHandlerBuilder MapEndpoint(IEndpointRouteBuilder endpoints) =>
        endpoints.MapGet("v1/tenant/kids/{childId}/item/{id}", Handler)
            .Produces<KidItemDto>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status404NotFound)
            .Tenant(KidsHttp.Tag, "Child closet piece", "One piece or draft — poll it while status is recognizing.");
}

public class StartItem : IEndpoint
{
    private static async Task<IResult> Handler([FromRoute] string childId, [FromBody] StartKidItemCommand request, [FromServices] IApiContext apiContext,
        [FromServices] IKidsService kids, [FromServices] IValidator<StartKidItemCommand> validator, HttpContext httpContext, CancellationToken ct) =>
        await KidsHttp.ValidateAsync(validator, request, ct)
        ?? (await kids.StartItemAsync(apiContext.TenantId, childId, request, httpContext.RequestLanguage(), ct)).ToHttp($"/v1/tenant/kids/{childId}/item/{request.UploadId}");

    public RouteHandlerBuilder MapEndpoint(IEndpointRouteBuilder endpoints) =>
        endpoints.MapPost("v1/tenant/kids/{childId}/item", Handler)
            .Produces<KidItemDto>(StatusCodes.Status202Accepted)
            .Problems(StatusCodes.Status402PaymentRequired, StatusCodes.Status403Forbidden, StatusCodes.Status404NotFound, StatusCodes.Status422UnprocessableEntity, StatusCodes.Status429TooManyRequests)
            .Validated()
            .Tenant(KidsHttp.Tag, "Start a piece from an item photo",
                "uploadId from POST v1/tenant/item/upload-url becomes the piece id. A photo of the ITEM only: one recognition job on Ai:FastTextModel (category incl. plush and figures, sub-type, name, brand, series, occasion, cosmetics age); a photo with a person is refused and deleted (failure personInPhoto). Same allowance as a wardrobe photo (402 item_recognition_limit_reached, 403 premium_required, 429 ai_limit_reached). manual = true, or Kids:RecognitionEnabled off, keeps the photo and skips AI.");
}

public class AddFromCatalog : IEndpoint
{
    private static async Task<IResult> Handler([FromRoute] string childId, [FromBody] AddKidCatalogItemCommand request, [FromServices] IApiContext apiContext,
        [FromServices] IKidsService kids, CancellationToken ct) =>
        (await kids.AddFromCatalogAsync(apiContext.TenantId, childId, request, ct)).ToHttp($"/v1/tenant/kids/{childId}/item");

    public RouteHandlerBuilder MapEndpoint(IEndpointRouteBuilder endpoints) =>
        endpoints.MapPost("v1/tenant/kids/{childId}/item/from-catalog", Handler)
            .Produces<KidItemDto>(StatusCodes.Status201Created)
            .Problems(StatusCodes.Status404NotFound, StatusCodes.Status422UnprocessableEntity)
            .Tenant(KidsHttp.Tag, "Add a catalog product to the child closet",
                "A kids catalog product (its name, brand, series, public image). 404 kid_product_not_found (not a kids product, retired, cosmetics without age); 422 kid_cosmetic_age_mismatch, kid_item_limit_reached. An open wish for the product is marked bought.");
}

public class SaveItem : IEndpoint
{
    private static async Task<IResult> Handler([FromRoute] string childId, [FromRoute] string id, [FromBody] SaveKidItemCommand request, [FromServices] IApiContext apiContext,
        [FromServices] IKidsService kids, [FromServices] IValidator<SaveKidItemCommand> validator, CancellationToken ct)
    {
        if (id.Length is 0 or > 64)
            return Results.NotFound();
        return await KidsHttp.ValidateAsync(validator, request, ct)
               ?? (await kids.SaveItemAsync(apiContext.TenantId, childId, id, request, ct)).ToHttp($"/v1/tenant/kids/{childId}/item/{id}");
    }

    public RouteHandlerBuilder MapEndpoint(IEndpointRouteBuilder endpoints) =>
        endpoints.MapPut("v1/tenant/kids/{childId}/item/{id}", Handler)
            .Produces<KidItemDto>(StatusCodes.Status200OK)
            .Produces<KidItemDto>(StatusCodes.Status201Created)
            .Problems(StatusCodes.Status404NotFound, StatusCodes.Status409Conflict, StatusCodes.Status422UnprocessableEntity)
            .Validated()
            .Tenant(KidsHttp.Tag, "Save a child closet piece",
                "The form (a draft from POST, or a new id without a photo). category required; name or brand required; subtype of the category; occasions for clothing / shoes only; series for plush / figures only; ageMin required for cosmetics (and not above the child's age, 422 kid_cosmetic_age_mismatch); shared only for plush, figures, bags and hair accessories.");
}

public class DeleteItem : IEndpoint
{
    private static async Task<IResult> Handler([FromRoute] string childId, [FromRoute] string id, [FromServices] IApiContext apiContext, [FromServices] IKidsService kids, CancellationToken ct) =>
        await kids.DeleteItemAsync(apiContext.TenantId, childId, id, ct) ? Results.NoContent() : Results.NotFound();

    public RouteHandlerBuilder MapEndpoint(IEndpointRouteBuilder endpoints) =>
        endpoints.MapDelete("v1/tenant/kids/{childId}/item/{id}", Handler)
            .Produces(StatusCodes.Status204NoContent)
            .Produces(StatusCodes.Status404NotFound)
            .Tenant(KidsHttp.Tag, "Remove a child closet piece", "The piece, its photo and its hearts.");
}

// ── Koleksiyonum, Kombinim, catalog ───────────────────────────────────────────────────────────────────────────────────

public class GetCollection : IEndpoint
{
    private static async Task<IResult> Handler([FromRoute] string childId, [FromServices] IApiContext apiContext, [FromServices] IKidsService kids, HttpContext httpContext, CancellationToken ct) =>
        await kids.ExistsAsync(apiContext.TenantId, childId, ct)
            ? Results.Ok(await kids.GetShelvesAsync(apiContext.TenantId, childId, httpContext.RequestLanguage(), ct))
            : Results.NotFound();

    public RouteHandlerBuilder MapEndpoint(IEndpointRouteBuilder endpoints) =>
        endpoints.MapGet("v1/tenant/kids/{childId}/collection", Handler)
            .Produces<IReadOnlyList<KidShelfDto>>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status404NotFound)
            .Tenant(KidsHttp.Tag, "Koleksiyonum", "Plush and figures on shelves by brand and series; a series shelf lists the series' catalog pieces the child lacks as missing (wished flag). No value, no price.");
}

public class GetOutfit : IEndpoint
{
    private static async Task<IResult> Handler([FromRoute] string childId, [FromQuery] string? occasion, [FromQuery] int? seed, [FromServices] IApiContext apiContext,
        [FromServices] IKidsService kids, CancellationToken ct)
    {
        if (!await kids.ExistsAsync(apiContext.TenantId, childId, ct))
            return Results.NotFound();
        var value = KidOccasion.Daily;
        if (!string.IsNullOrEmpty(occasion) && (!System.Enum.TryParse(occasion, true, out value) || !System.Enum.IsDefined(value)))
            return ApiResults.Problem(StatusCodes.Status400BadRequest, "occasion_invalid");
        return Results.Ok(await kids.GetOutfitAsync(apiContext.TenantId, childId, value, seed ?? 0, ct));
    }

    public RouteHandlerBuilder MapEndpoint(IEndpointRouteBuilder endpoints) =>
        endpoints.MapGet("v1/tenant/kids/{childId}/outfit", Handler)
            .Produces<KidOutfitDto>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status404NotFound)
            .Tenant(KidsHttp.Tag, "Kombinim",
                "A rule-based outfit (no AI) for occasion daily | school | special: a dress or a top and a bottom, shoes, then a bag and a hair accessory. Toys, figures and cosmetics never enter. seed = another combination. Shown as a piece collage; no try-on on a child profile.");
}

public class GetCatalog : IEndpoint
{
    private static async Task<IResult> Handler([FromRoute] string childId, [FromQuery] string? category, [FromQuery] string? q, [FromQuery] string? pageToken, [FromQuery] int? limit,
        [FromServices] IApiContext apiContext, [FromServices] IKidsService kids, HttpContext httpContext, CancellationToken ct)
    {
        if (!await kids.ExistsAsync(apiContext.TenantId, childId, ct))
            return Results.NotFound();
        KidCategory? value = null;
        if (!string.IsNullOrEmpty(category))
        {
            if (!System.Enum.TryParse<KidCategory>(category, true, out var parsed) || !System.Enum.IsDefined(parsed))
                return ApiResults.Problem(StatusCodes.Status400BadRequest, "category_invalid");
            value = parsed;
        }
        return Results.Ok(await kids.GetCatalogAsync(apiContext.TenantId, childId, value, q, pageToken, limit ?? 24, httpContext.RequestLanguage(), ct));
    }

    public RouteHandlerBuilder MapEndpoint(IEndpointRouteBuilder endpoints) =>
        endpoints.MapGet("v1/tenant/kids/{childId}/catalog", Handler)
            .Produces<KidCatalogPageDto>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status404NotFound)
            .Tenant(KidsHttp.Tag, "Kids catalog",
                "Kids products only, newest first (never by price), without price, price band or link; owned / wished flags. Kids cosmetics only with the maker's age.");
}

// ── Wish list ─────────────────────────────────────────────────────────────────────────────────────────────────────────

public class GetWishes : IEndpoint
{
    private static async Task<IResult> Handler([FromRoute] string childId, [FromServices] IApiContext apiContext, [FromServices] IKidsService kids, HttpContext httpContext, CancellationToken ct) =>
        await kids.ExistsAsync(apiContext.TenantId, childId, ct)
            ? Results.Ok(await kids.GetWishesAsync(apiContext.TenantId, childId, httpContext.RequestLanguage(), ct))
            : Results.NotFound();

    public RouteHandlerBuilder MapEndpoint(IEndpointRouteBuilder endpoints) =>
        endpoints.MapGet("v1/tenant/kids/{childId}/wish", Handler)
            .Produces<IReadOnlyList<KidWishDto>>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status404NotFound)
            .Tenant(KidsHttp.Tag, "Child wish list", "The child's wishes (open = sent to the parent, bought). No price.");
}

public class AddWish : IEndpoint
{
    private static async Task<IResult> Handler([FromRoute] string childId, [FromBody] AddWishRequest request, [FromServices] IApiContext apiContext, [FromServices] IKidsService kids,
        HttpContext httpContext, CancellationToken ct) =>
        (await kids.AddWishAsync(apiContext.TenantId, childId, request.ProductId ?? "", httpContext.RequestLanguage(), ct)).ToHttp($"/v1/tenant/kids/{childId}/wish");

    public RouteHandlerBuilder MapEndpoint(IEndpointRouteBuilder endpoints) =>
        endpoints.MapPost("v1/tenant/kids/{childId}/wish", Handler)
            .Produces<KidWishDto>(StatusCodes.Status201Created)
            .Produces<KidWishDto>(StatusCodes.Status200OK)
            .Problems(StatusCodes.Status404NotFound, StatusCodes.Status422UnprocessableEntity)
            .Tenant(KidsHttp.Tag, "Add a wish", "productId of a kids catalog product (a missing series piece or from the kids catalog). It goes to the parent; the child cannot buy. 200 when already open; 422 kid_wish_limit_reached.");
}

public class DeleteWish : IEndpoint
{
    private static async Task<IResult> Handler([FromRoute] string childId, [FromRoute] string productId, [FromServices] IApiContext apiContext, [FromServices] IKidsService kids, CancellationToken ct) =>
        await kids.DeleteWishAsync(apiContext.TenantId, childId, productId, ct) ? Results.NoContent() : Results.NotFound();

    public RouteHandlerBuilder MapEndpoint(IEndpointRouteBuilder endpoints) =>
        endpoints.MapDelete("v1/tenant/kids/{childId}/wish/{productId}", Handler)
            .Produces(StatusCodes.Status204NoContent)
            .Produces(StatusCodes.Status404NotFound)
            .Tenant(KidsHttp.Tag, "Remove a wish", "The child or the parent takes a wish back.");
}

public class GetParentWishes : IEndpoint
{
    private static async Task<IResult> Handler([FromServices] IApiContext apiContext, [FromServices] IKidsService kids, CancellationToken ct) =>
        Results.Ok(await kids.GetParentWishesAsync(apiContext.TenantId, ct));

    public RouteHandlerBuilder MapEndpoint(IEndpointRouteBuilder endpoints) =>
        endpoints.MapGet("v1/tenant/kids/wish", Handler)
            .Produces<IReadOnlyList<ParentWishDto>>(StatusCodes.Status200OK)
            .ParentOnly()
            .Tenant(KidsHttp.Tag, "The children's wishes (parent)", "Every child's wishes with the catalog product (price, availability) for the parent's \"Satın al\" (the store's own affiliate flow). Open first. Parent only.");
}

public class SetWishStatus : IEndpoint
{
    private static async Task<IResult> Handler([FromRoute] string childId, [FromRoute] string productId, [FromBody] WishStatusCommand request, [FromServices] IApiContext apiContext,
        [FromServices] IKidsService kids, CancellationToken ct) =>
        !System.Enum.IsDefined(request.Status)
            ? ApiResults.Problem(StatusCodes.Status400BadRequest, "status_invalid")
            : (await kids.SetWishStatusAsync(apiContext.TenantId, childId, productId, request.Status, ct)).ToHttp();

    public RouteHandlerBuilder MapEndpoint(IEndpointRouteBuilder endpoints) =>
        endpoints.MapPut("v1/tenant/kids/{childId}/wish/{productId}/status", Handler)
            .Produces<ParentWishDto>(StatusCodes.Status200OK)
            .Problems(StatusCodes.Status404NotFound)
            .Validated()
            .ParentOnly()
            .Tenant(KidsHttp.Tag, "Mark a wish (parent)", "status open | bought (\"Alındı\"). Parent only.");
}

// ── Friends and hearts ────────────────────────────────────────────────────────────────────────────────────────────────

public class CreateFriendCode : IEndpoint
{
    private static async Task<IResult> Handler([FromRoute] string childId, [FromServices] IApiContext apiContext, [FromServices] IKidsService kids, CancellationToken ct) =>
        (await kids.CreateFriendCodeAsync(apiContext.TenantId, childId, ct)).ToHttp();

    public RouteHandlerBuilder MapEndpoint(IEndpointRouteBuilder endpoints) =>
        endpoints.MapPost("v1/tenant/kids/{childId}/friend-code", Handler)
            .Produces<FriendCodeDto>(StatusCodes.Status201Created)
            .Problems(StatusCodes.Status404NotFound)
            .ParentOnly()
            .Tenant(KidsHttp.Tag, "Create a friend code (parent)", "A one-time code (XXXX-XXXX, Kids:FriendCodeDays) the parent shares with another parent; a new code replaces the open one. Parent only.");
}

public class AcceptFriendCode : IEndpoint
{
    private static async Task<IResult> Handler([FromRoute] string childId, [FromBody] FriendCodeCommand request, [FromServices] IApiContext apiContext,
        [FromServices] IKidsService kids, [FromServices] IValidator<FriendCodeCommand> validator, CancellationToken ct) =>
        await KidsHttp.ValidateAsync(validator, request, ct) ?? (await kids.AcceptFriendCodeAsync(apiContext.TenantId, childId, request.Code, ct)).ToHttp($"/v1/tenant/kids/{childId}/friend");

    public RouteHandlerBuilder MapEndpoint(IEndpointRouteBuilder endpoints) =>
        endpoints.MapPost("v1/tenant/kids/{childId}/friend", Handler)
            .Produces<KidFriendDto>(StatusCodes.Status201Created)
            .Problems(StatusCodes.Status404NotFound, StatusCodes.Status409Conflict, StatusCodes.Status422UnprocessableEntity)
            .Validated()
            .ParentOnly()
            .Tenant(KidsHttp.Tag, "Enter a friend code (parent)",
                "The second parent's approval: the friendship starts (both parents approved). 422 friend_code_invalid (unknown, expired, used), friend_code_own_child, kid_friend_limit_reached; 409 already_friends. Parent only.");
}

public class GetFriends : IEndpoint
{
    private static async Task<IResult> Handler([FromRoute] string childId, [FromServices] IApiContext apiContext, [FromServices] IKidsService kids, CancellationToken ct) =>
        await kids.ExistsAsync(apiContext.TenantId, childId, ct) ? Results.Ok(await kids.GetFriendsAsync(apiContext.TenantId, childId, ct)) : Results.NotFound();

    public RouteHandlerBuilder MapEndpoint(IEndpointRouteBuilder endpoints) =>
        endpoints.MapGet("v1/tenant/kids/{childId}/friend", Handler)
            .Produces<IReadOnlyList<KidFriendDto>>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status404NotFound)
            .Tenant(KidsHttp.Tag, "Approved friends", "The child's friends (approved by both parents): name and avatar only. No messaging, no public profile.");
}

public class RemoveFriend : IEndpoint
{
    private static async Task<IResult> Handler([FromRoute] string childId, [FromRoute] string friendshipId, [FromServices] IApiContext apiContext, [FromServices] IKidsService kids, CancellationToken ct) =>
        await kids.RemoveFriendAsync(apiContext.TenantId, childId, friendshipId, ct) ? Results.NoContent() : Results.NotFound();

    public RouteHandlerBuilder MapEndpoint(IEndpointRouteBuilder endpoints) =>
        endpoints.MapDelete("v1/tenant/kids/{childId}/friend/{friendshipId}", Handler)
            .Produces(StatusCodes.Status204NoContent)
            .Produces(StatusCodes.Status404NotFound)
            .ParentOnly()
            .Tenant(KidsHttp.Tag, "Remove a friend (parent)", "Ends the friendship on both sides; the hearts given under it go too. Parent only.");
}

public class GetFriendShelf : IEndpoint
{
    private static async Task<IResult> Handler([FromRoute] string childId, [FromRoute] string friendshipId, [FromServices] IApiContext apiContext, [FromServices] IKidsService kids, CancellationToken ct) =>
        await kids.GetFriendShelfAsync(apiContext.TenantId, childId, friendshipId, ct) is { } shelf ? Results.Ok(shelf) : Results.NotFound();

    public RouteHandlerBuilder MapEndpoint(IEndpointRouteBuilder endpoints) =>
        endpoints.MapGet("v1/tenant/kids/{childId}/friend/{friendshipId}/shelf", Handler)
            .Produces<KidFriendShelfDto>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status404NotFound)
            .Tenant(KidsHttp.Tag, "A friend's shelf", "The friend's shared collection, bags and hair accessories (only when the friend's parent switched sharing on) with hearts. Never a price or value.");
}

public class PutHeart : IEndpoint
{
    private static async Task<IResult> Handler([FromRoute] string childId, [FromRoute] string friendshipId, [FromRoute] string itemId, [FromServices] IApiContext apiContext,
        [FromServices] IKidsService kids, CancellationToken ct) =>
        (await kids.SetHeartAsync(apiContext.TenantId, childId, friendshipId, itemId, true, ct)).ToHttp();

    public RouteHandlerBuilder MapEndpoint(IEndpointRouteBuilder endpoints) =>
        endpoints.MapPut("v1/tenant/kids/{childId}/friend/{friendshipId}/item/{itemId}/heart", Handler)
            .Produces<KidSharedItemDto>(StatusCodes.Status200OK)
            .Problems(StatusCodes.Status404NotFound)
            .Tenant(KidsHttp.Tag, "Leave a heart", "One heart per friend and piece (idempotent). 404 kid_friend_not_found, not_shared.");
}

public class DeleteHeart : IEndpoint
{
    private static async Task<IResult> Handler([FromRoute] string childId, [FromRoute] string friendshipId, [FromRoute] string itemId, [FromServices] IApiContext apiContext,
        [FromServices] IKidsService kids, CancellationToken ct) =>
        (await kids.SetHeartAsync(apiContext.TenantId, childId, friendshipId, itemId, false, ct)).ToHttp();

    public RouteHandlerBuilder MapEndpoint(IEndpointRouteBuilder endpoints) =>
        endpoints.MapDelete("v1/tenant/kids/{childId}/friend/{friendshipId}/item/{itemId}/heart", Handler)
            .Produces<KidSharedItemDto>(StatusCodes.Status200OK)
            .Problems(StatusCodes.Status404NotFound)
            .Tenant(KidsHttp.Tag, "Take a heart back", "Removes this friend's heart from the piece.");
}
