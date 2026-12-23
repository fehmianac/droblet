using Domain.Services;
using Api.Infrastructure.Contract;
using Api.Infrastructure.Extensions;
using Domain.Constant;
using Domain.Context;
using Domain.Domain;
using Domain.Entity;
using Domain.Enum;
using Domain.Manager;
using FluentValidation;
using FluentValidation.Results;
using Microsoft.AspNetCore.Mvc;

namespace Api.Endpoints.V1.Tenant.BodyProfile;

public class Put : IEndpoint
{
    private static async Task<IResult> Handler(
        [FromBody] UpdateBodyProfileRequest request,
        [FromServices] IApiContext apiContext,
        [FromServices] IRepository repository,
        [FromServices] IValidator<UpdateBodyProfileRequest> validator,
        [FromServices] TimeProvider timeProvider,
        CancellationToken cancellationToken)
    {
        var validation = await validator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
            return Results.BadRequest(validation.Errors.ToProblemDetails());
        // Body types are per segment (women: hourglass … ; men: triangle, oval, trapezoid …; rectangle, inverted triangle, unsure: both).
        if (request.BodyType is { } chosen && !SegmentTaxonomy.AllowsBodyType(await repository.UserSegmentAsync(apiContext.TenantId, cancellationToken), chosen))
            return Results.BadRequest(new[] { new ValidationFailure(nameof(request.BodyType), "body type not offered for this segment") { ErrorCode = "body_type_not_in_segment" } }.ToProblemDetails());

        var pk = BodyProfileEntity.GetPk(apiContext.TenantId);
        var entity = await repository.GetAsync<BodyProfileEntity>(pk, BodyProfileEntity.GetSk(), cancellationToken);
        if (entity is null && request.BaseVersion != 0)
            return Results.NotFound();
        if (entity is not null && entity.Version != request.BaseVersion)
            return Results.Conflict(entity.ToDto());

        entity ??= new BodyProfileEntity { TenantId = apiContext.TenantId };
        entity.HeightCm = request.HeightCm;
        entity.WeightKg = request.WeightKg;
        entity.Size = request.Size;
        // Optional: omitted / null keeps the stored body type (older clients never send it).
        if (request.BodyType is { } bodyType)
            entity.BodyType = bodyType;
        // Older clients never send the bottom / shoe size: omitted keeps them, "" clears.
        if (request.BottomSize is not null)
            entity.BottomSize = request.BottomSize.Trim() is { Length: > 0 } bottom ? bottom.ToUpperInvariant() : null;
        if (request.ShoeSize is not null)
            entity.ShoeSize = request.ShoeSize.Trim() is { Length: > 0 } shoe ? shoe.Replace(',', '.') : null;
        entity.UpdatedAt = timeProvider.GetUtcNow().UtcDateTime;

        if (!await repository.SaveIfVersionAsync(entity, request.BaseVersion, cancellationToken))
        {
            var current = await repository.GetAsync<BodyProfileEntity>(pk, BodyProfileEntity.GetSk(), cancellationToken);
            return current is null ? Results.NotFound() : Results.Conflict(current.ToDto());
        }

        return Results.Ok(entity.ToDto());
    }

    public RouteHandlerBuilder MapEndpoint(IEndpointRouteBuilder endpoints)
    {
        return endpoints.MapPut("v1/tenant/body-profile", Handler)
            .RequireConsent(c => c.Argument<UpdateBodyProfileRequest>()?.WeightKg is not null ? ConsentRules.Weight : [])
            .Produces<BodyProfileDto>(StatusCodes.Status200OK)
            .Produces<HttpValidationProblemDetails>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status404NotFound)
            .Produces<BodyProfileDto>(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status500InternalServerError)
            .RequireAuthorization(ClaimNames.TenantUserPolicy)
            .WithSummary("Create or update body profile")
            .WithDescription("Height 100–230 cm, weight optional 30–250 kg, size (the top size), bottomSize / shoeSize optional (omitted = unchanged, \"\" clears; letters or 24–60, EU 33–50 with halves), bodyType optional (omitted = unchanged): women hourglass | pear | apple | rectangle | invertedTriangle | unsure; " +
                             "men rectangle | invertedTriangle | triangle | oval | trapezoid | unsure (GET v1/config bodyTypes; another segment's type = 400 body_type_not_in_segment). baseVersion 0 creates.")
            .WithTags("Tenant BodyProfile");
    }
}

/// <param name="BottomSize">Optional: omitted keeps the stored one, "" clears it.</param>
/// <param name="ShoeSize">Optional: omitted keeps the stored one, "" clears it.</param>
public record UpdateBodyProfileRequest(int HeightCm, decimal? WeightKg, ClothingSize Size, long BaseVersion, BodyType? BodyType = null,
    string? BottomSize = null, string? ShoeSize = null);

public class UpdateBodyProfileRequestValidator : AbstractValidator<UpdateBodyProfileRequest>
{
    public UpdateBodyProfileRequestValidator()
    {
        RuleFor(x => x.HeightCm).InclusiveBetween(100, 230).WithErrorCode("height_out_of_range");
        RuleFor(x => x.WeightKg).InclusiveBetween(30m, 250m).WithErrorCode("weight_out_of_range").When(x => x.WeightKg is not null);
        RuleFor(x => x.Size).IsInEnum().WithErrorCode("size_invalid");
        RuleFor(x => x.BodyType).IsInEnum().WithErrorCode("body_type_invalid").When(x => x.BodyType is not null);
        RuleFor(x => x.BottomSize).Must(s => s!.Trim().Length == 0 || SizeRules.IsBottomSize(s)).WithErrorCode("bottom_size_invalid").When(x => x.BottomSize is not null);
        RuleFor(x => x.ShoeSize).Must(s => s!.Trim().Length == 0 || SizeRules.IsShoeSize(s)).WithErrorCode("shoe_size_invalid").When(x => x.ShoeSize is not null);
        RuleFor(x => x.BaseVersion).GreaterThanOrEqualTo(0).WithErrorCode("base_version_invalid");
    }
}
