using Api.Contracts;
using Api.Infrastructure.Contract;
using Domain.Constant;
using Domain.Context;
using Domain.Services;
using Microsoft.AspNetCore.Mvc;

namespace Api.Endpoints.V1.Tenant.BrandFollow;

/// <summary>The followed brands ("Markalarım"): the product card's follow shortcut writes the same list.</summary>
public sealed record BrandFollowsDto(IReadOnlyList<string> BrandIds);

public sealed record PutBrandFollowsRequest(IReadOnlyList<string>? BrandIds);

public class Get : IEndpoint
{
    private static async Task<IResult> Handler([FromServices] IApiContext apiContext, [FromServices] IBrandFollowService follows, CancellationToken ct) =>
        Results.Ok(new BrandFollowsDto(await follows.GetAsync(apiContext.TenantId, ct)));

    public RouteHandlerBuilder MapEndpoint(IEndpointRouteBuilder endpoints) =>
        endpoints.MapGet("v1/tenant/brand-follow", Handler)
            .Produces<BrandFollowsDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status500InternalServerError)
            .RequireAuthorization(ClaimNames.TenantUserPolicy)
            .WithSummary("Followed brands")
            .WithDescription("The live brands the user follows that are listed to their segment, earliest followed first.")
            .WithTags("Tenant Brand Follow");
}

public class Put : IEndpoint
{
    private static async Task<IResult> Handler(
        [FromBody] PutBrandFollowsRequest request, [FromServices] IApiContext apiContext, [FromServices] IBrandFollowService follows, CancellationToken ct)
    {
        if (request.BrandIds is null)
            return StoreResults.BadQuery();
        var outcome = await follows.SetAsync(apiContext.TenantId, request.BrandIds, ct);
        return StoreResults.BrandFollowError(outcome) ?? Results.Ok(new BrandFollowsDto(await follows.GetAsync(apiContext.TenantId, ct)));
    }

    public RouteHandlerBuilder MapEndpoint(IEndpointRouteBuilder endpoints) =>
        endpoints.MapPut("v1/tenant/brand-follow", Handler)
            .Produces<BrandFollowsDto>(StatusCodes.Status200OK)
            .Produces<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)
            .ProducesProblem(StatusCodes.Status500InternalServerError)
            .RequireAuthorization(ClaimNames.TenantUserPolicy)
            .WithSummary("Set the followed brands")
            .WithDescription("Replaces the list (onboarding step, Profil › Markalarım). An empty list = every brand alike.")
            .WithTags("Tenant Brand Follow");
}

public class PutOne : IEndpoint
{
    private static async Task<IResult> Handler(
        [FromRoute] string brandId, [FromServices] IApiContext apiContext, [FromServices] IBrandFollowService follows, CancellationToken ct) =>
        StoreResults.BrandFollowError(await follows.FollowAsync(apiContext.TenantId, brandId, ct)) ?? Results.NoContent();

    public RouteHandlerBuilder MapEndpoint(IEndpointRouteBuilder endpoints) =>
        endpoints.MapPut("v1/tenant/brand-follow/{brandId}", Handler)
            .Produces(StatusCodes.Status204NoContent)
            .Produces<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)
            .ProducesProblem(StatusCodes.Status500InternalServerError)
            .RequireAuthorization(ClaimNames.TenantUserPolicy)
            .WithSummary("Follow a brand")
            .WithDescription("\"Markayı takip et\" on the product card. Idempotent.")
            .WithTags("Tenant Brand Follow");
}

public class DeleteOne : IEndpoint
{
    private static async Task<IResult> Handler(
        [FromRoute] string brandId, [FromServices] IApiContext apiContext, [FromServices] IBrandFollowService follows, CancellationToken ct)
    {
        await follows.UnfollowAsync(apiContext.TenantId, brandId, ct);
        return Results.NoContent();
    }

    public RouteHandlerBuilder MapEndpoint(IEndpointRouteBuilder endpoints) =>
        endpoints.MapDelete("v1/tenant/brand-follow/{brandId}", Handler)
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status500InternalServerError)
            .RequireAuthorization(ClaimNames.TenantUserPolicy)
            .WithSummary("Unfollow a brand")
            .WithDescription("\"Takibi bırak\". Idempotent.")
            .WithTags("Tenant Brand Follow");
}
