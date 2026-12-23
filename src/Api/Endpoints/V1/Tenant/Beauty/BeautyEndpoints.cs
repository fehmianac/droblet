using Api.Contracts;
using Api.Infrastructure.Contract;
using Api.Infrastructure.Extensions;
using Domain.Context;
using Domain.Services;
using FluentValidation;
using Microsoft.AspNetCore.Mvc;

namespace Api.Endpoints.V1.Tenant.Beauty;

// Güzellik çantası (request 2026-12-23 §4, canvas 10g / 12g / 11g). Never a wardrobe piece.

public class StartBeautyCommandValidator : AbstractValidator<StartBeautyCommand>
{
    public StartBeautyCommandValidator()
    {
        RuleFor(x => x.UploadId).NotEmpty().WithErrorCode("upload_id_required").MaximumLength(64).WithErrorCode("upload_id_invalid");
        RuleFor(x => x.RequestId).MaximumLength(64).WithErrorCode("request_id_invalid");
    }
}

public class SaveBeautyCommandValidator : AbstractValidator<SaveBeautyCommand>
{
    public SaveBeautyCommandValidator()
    {
        RuleFor(x => x.Type).NotNull().WithErrorCode("type_required").IsInEnum().WithErrorCode("type_invalid");
        RuleFor(x => x.Brand).MaximumLength(BeautyCatalog.MaxBrand).WithErrorCode("brand_too_long");
        RuleFor(x => x.Name).MaximumLength(BeautyCatalog.MaxName).WithErrorCode("name_too_long");
        RuleFor(x => x).Must(x => !string.IsNullOrWhiteSpace(x.Brand) || !string.IsNullOrWhiteSpace(x.Name)).WithErrorCode("name_required");
        RuleFor(x => x).Must(x => BeautyCatalog.IsSubtype(x.Type, string.IsNullOrWhiteSpace(x.Subtype) ? null : x.Subtype)).WithErrorCode("subtype_invalid");
        RuleFor(x => x.ShadeName).MaximumLength(BeautyCatalog.MaxShadeName).WithErrorCode("shade_name_too_long");
        RuleFor(x => x.ShadeHex).Must(h => string.IsNullOrWhiteSpace(h) || BeautyCatalog.IsHex(h.Trim())).WithErrorCode("shade_hex_invalid");
        RuleFor(x => x.Amount).MaximumLength(BeautyCatalog.MaxAmount).WithErrorCode("amount_too_long");
        RuleFor(x => x.BaseVersion).GreaterThan(0).When(x => x.BaseVersion is not null).WithErrorCode("base_version_invalid");
    }
}

public class GetAll : IEndpoint
{
    private static async Task<IResult> Handler([FromServices] IApiContext apiContext, [FromServices] IBeautyService beauty, CancellationToken ct) =>
        Results.Ok(await beauty.GetAllAsync(apiContext.TenantId, ct));

    public RouteHandlerBuilder MapEndpoint(IEndpointRouteBuilder endpoints) =>
        endpoints.MapGet("v1/tenant/beauty", Handler)
            .Produces<IReadOnlyList<BeautyItemDto>>(StatusCodes.Status200OK)
            .Tenant("Tenant Beauty", "Beauty bag", "The saved beauty products, newest first (drafts are not listed). imageUrl is a presigned GET.");
}

public class Get : IEndpoint
{
    private static async Task<IResult> Handler([FromRoute] string id, [FromServices] IApiContext apiContext, [FromServices] IBeautyService beauty, CancellationToken ct) =>
        await beauty.GetAsync(apiContext.TenantId, id, ct) is { } item ? Results.Ok(item) : Results.NotFound();

    public RouteHandlerBuilder MapEndpoint(IEndpointRouteBuilder endpoints) =>
        endpoints.MapGet("v1/tenant/beauty/{id}", Handler)
            .Produces<BeautyItemDto>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status404NotFound)
            .Tenant("Tenant Beauty", "Beauty product", "One product or draft — poll it while status is recognizing (or follow its jobId).");
}

public class Post : IEndpoint
{
    private static async Task<IResult> Handler(
        [FromBody] StartBeautyCommand request,
        [FromServices] IApiContext apiContext,
        [FromServices] IBeautyService beauty,
        [FromServices] IValidator<StartBeautyCommand> validator,
        HttpContext httpContext,
        CancellationToken ct)
    {
        var validation = await validator.ValidateAsync(request, ct);
        if (!validation.IsValid)
            return Results.BadRequest(validation.Errors.ToProblemDetails());
        return (await beauty.StartAsync(apiContext.TenantId, request, httpContext.RequestLanguage(), ct)).ToHttp("/v1/tenant/beauty");
    }

    public RouteHandlerBuilder MapEndpoint(IEndpointRouteBuilder endpoints) =>
        endpoints.MapPost("v1/tenant/beauty", Handler)
            .Produces<BeautyItemDto>(StatusCodes.Status202Accepted)
            .Problems(StatusCodes.Status402PaymentRequired, StatusCodes.Status403Forbidden, StatusCodes.Status404NotFound, StatusCodes.Status422UnprocessableEntity)
            .Validated()
            .Tenant("Tenant Beauty", "Start a beauty product from a photo",
                "uploadId from POST v1/tenant/item/upload-url becomes the product id. One recognition job (Ai:FastTextModel): brand, name, type, makeup sub-type and shade, amount. Uses the same lifetime recognition allowance as a wardrobe photo (402 item_recognition_limit_reached, 403 premium_required, 429 ai_limit_reached). manual = true keeps the photo and skips AI. The draft is listed only after PUT.");
}

public class Put : IEndpoint
{
    private static async Task<IResult> Handler(
        [FromRoute] string id,
        [FromBody] SaveBeautyCommand request,
        [FromServices] IApiContext apiContext,
        [FromServices] IBeautyService beauty,
        [FromServices] IValidator<SaveBeautyCommand> validator,
        CancellationToken ct)
    {
        if (id.Length is 0 or > 64)
            return Results.NotFound();
        var validation = await validator.ValidateAsync(request, ct);
        if (!validation.IsValid)
            return Results.BadRequest(validation.Errors.ToProblemDetails());
        return (await beauty.SaveAsync(apiContext.TenantId, id, request, ct)).ToHttp($"/v1/tenant/beauty/{id}");
    }

    public RouteHandlerBuilder MapEndpoint(IEndpointRouteBuilder endpoints) =>
        endpoints.MapPut("v1/tenant/beauty/{id}", Handler)
            .Produces<BeautyItemDto>(StatusCodes.Status200OK)
            .Produces<BeautyItemDto>(StatusCodes.Status201Created)
            .Problems(StatusCodes.Status409Conflict, StatusCodes.Status422UnprocessableEntity)
            .Validated()
            .Tenant("Tenant Beauty", "Save a beauty product",
                "Saves the form (a draft from POST, or a new id for a product without a photo) and puts it in the bag. type required; brand or name required; subtype, shadeName and shadeHex are makeup's only (dropped otherwise). baseVersion optional (409 version_conflict with the current product). 422 beauty_limit_reached above 500 products.");
}

public class Delete : IEndpoint
{
    private static async Task<IResult> Handler([FromRoute] string id, [FromServices] IApiContext apiContext, [FromServices] IBeautyService beauty, CancellationToken ct) =>
        await beauty.DeleteAsync(apiContext.TenantId, id, ct) ? Results.NoContent() : Results.NotFound();

    public RouteHandlerBuilder MapEndpoint(IEndpointRouteBuilder endpoints) =>
        endpoints.MapDelete("v1/tenant/beauty/{id}", Handler)
            .Produces(StatusCodes.Status204NoContent)
            .Produces(StatusCodes.Status404NotFound)
            .Tenant("Tenant Beauty", "Remove a beauty product", "Deletes the product (or draft) and its photo.");
}
