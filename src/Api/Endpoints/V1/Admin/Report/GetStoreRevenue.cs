using Api.Contracts;
using Api.Infrastructure.Contract;
using Api.Infrastructure.Extensions;
using Domain.Services;
using Domain.Services.Admin;
using Infrastructure.Services.Purchases;
using Microsoft.AspNetCore.Mvc;

namespace Api.Endpoints.V1.Admin.Report;

public class GetStoreRevenue : IEndpoint
{
    private static async Task<IResult> Handler(
        [FromQuery] string? from,
        [FromQuery] string? to,
        [FromQuery] bool? includeTest,
        [FromServices] IStoreRevenueService revenue,
        [FromServices] TimeProvider timeProvider,
        CancellationToken cancellationToken)
    {
        var today = DateOnly.FromDateTime(timeProvider.GetUtcNow().UtcDateTime);
        if (!QueryParsing.TryRange(from, to, today, maxDays: 366, out var start, out var end))
            return StoreResults.BadQuery();

        return Results.Ok(await revenue.GetReportAsync(start, end, includeTest ?? false, cancellationToken));
    }

    public RouteHandlerBuilder MapEndpoint(IEndpointRouteBuilder endpoints)
    {
        return endpoints.MapGet("v1/admin/report/store", Handler)
            .Produces<StoreRevenueReport>(StatusCodes.Status200OK)
            .Produces<ProblemDetails>(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status500InternalServerError)
            .RequireAdmin(AdminPermissions.AnalyticsView)
            .WithSummary("Subscription and credit pack revenue")
            .WithDescription("from / to = yyyy-MM-dd (UTC, inclusive; default last 30 days, max 366). Store charges (first purchase, renewal, pack) by the day they were paid, with what the store charged (gross, before the store fee; minor units per currency, money of buckets and days in primaryCurrency), refunds against the charge they refund, current subscribers and the latest 500 charges. includeTest=true also counts sandbox / Xcode purchases and test accounts.")
            .WithTags("Admin Report");
    }
}
