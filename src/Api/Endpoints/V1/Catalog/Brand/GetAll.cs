using System.Text.Json;
using Api.Contracts;
using Api.Infrastructure.Contract;
using Api.Infrastructure.Extensions;
using Domain.Constant;
using Domain.Context;
using Domain.Domain;
using Domain.Entity;
using Domain.Enum;
using Domain.Manager;
using Domain.Options;
using Domain.Services;
using Domain.Validation;
using FluentValidation;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace Api.Endpoints.V1.Catalog.Brand;

public class GetAll : IEndpoint
{
    private static async Task<IResult> Handler(
        [FromServices] ICatalogService catalog,
        [FromServices] IApiContext apiContext,
        [FromServices] IRepository repository,
        [FromServices] IBrandFollowService follows,
        CancellationToken cancellationToken)
    {
        // Markalarım: listed to the user's segment (a men-only brand is not offered to women), with the user's follow mark.
        var segment = await repository.UserSegmentAsync(apiContext.TenantId, cancellationToken);
        var followed = await follows.FollowedIdsAsync(apiContext.TenantId, cancellationToken);
        var brands = await catalog.GetBrandsAsync(cancellationToken);
        return Results.Ok(brands
            .Where(b => !b.Retired && SegmentPolicy.ShowsBrand(b.Segment, segment))
            .OrderBy(b => b.Name, StringComparer.OrdinalIgnoreCase)
            .Select(b => b.ToDto() with { Followed = followed.Contains(b.Id) })
            .ToList());
    }

    public RouteHandlerBuilder MapEndpoint(IEndpointRouteBuilder endpoints)
    {
        return endpoints.MapGet("v1/catalog/brand", Handler)
            .Produces<List<BrandDto>>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status500InternalServerError)
            .RequireAuthorization(ClaimNames.TenantUserPolicy)
            .WithSummary("Brands")
            .WithDescription("Active brands listed to the user's segment (the brand filter, Markalarım), each with followed.")
            .WithTags("Catalog");
    }
}
