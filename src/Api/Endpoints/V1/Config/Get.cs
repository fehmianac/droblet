using Api.Contracts;
using Api.Infrastructure.Contract;
using Api.Infrastructure.Extensions;
using Domain.Domain;
using Domain.Options;
using Domain.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace Api.Endpoints.V1.Config;

public class Get : IEndpoint
{
    private static IResult Handler(
        [FromServices] IOptionsMonitor<SegmentOptions> segments,
        [FromServices] IOptionsMonitor<TeenOptions> teen,
        [FromServices] IOptionsMonitor<KidsOptions> kids,
        HttpContext httpContext)
    {
        var language = Localized.Language(null, httpContext.RequestLanguage());
        return Results.Ok(AppConfigDto.Build(segments.CurrentValue, language, v => StartupExtensions.EnumNaming.ConvertName(v.ToString()))
            with { Teen = TeenConfigDto.From(teen.CurrentValue), Kids = KidsConfigDto.From(kids.CurrentValue), TestPush = TestPushRules.IsAvailable(StorageKeys.Stage) });
    }

    public RouteHandlerBuilder MapEndpoint(IEndpointRouteBuilder endpoints)
    {
        return endpoints.MapGet("v1/config", Handler)
            .Produces<AppConfigDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status500InternalServerError)
            .AllowAnonymous()
            .WithSummary("App configuration: open segments and the per segment choices")
            .WithDescription("No sign-in needed (onboarding). segments.available = the segments a user may choose now (Segments:Available; the others are shown as \"Yakında\"; teen is never open). " +
                             "bodyTypes / styleTags / subcategories are keyed by segment (women, men): ids with their names in the Accept-Language (tr fallback). " +
                             "Sub-types only filter the pickers: item writes accept any id. teen = { enabled, minimumAge, adultAge, tryOnEnabled } (docs/api/teen.md §2). kids = { enabled, minAge, maxAge, consentTextVersion, avatars } (docs/api/kids.md §2). testPush = true on the non-prod stages: Profil shows \"Deneme bildirimi gönder\" (POST v1/tenant/notification/test-push).")
            .WithTags("Config");
    }
}
