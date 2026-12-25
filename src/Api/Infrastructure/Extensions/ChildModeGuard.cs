using Domain.Constant;

namespace Api.Infrastructure.Extensions;

/// <summary>Marks a Çocuk dolabı route the parent only may call (never in child mode).</summary>
public sealed class ParentOnlyMetadata;

/// <summary>
/// Çocuk dolabı child mode (docs/api/kids.md §3). A child has no account: while the app shows a child profile it sends every
/// request with the parent's token and <c>X-Droblet-Child: {childId}</c>. With that header the server answers only the child's
/// own kids routes (and the few the app needs to run: config, profile, token refresh, the item photo upload, the PIN check that
/// ends child mode); everything else — store, cart, checkout, purchases, social, try-on ("Üzerimde gör"), photos, palette,
/// stylist, settings — is 403 child_mode_restricted, and parent routes (profiles, friends, wish purchases) are 403 parent_only.
/// Leaving child mode needs the parent PIN (POST v1/tenant/kids/pin/verify).
/// </summary>
public static class ChildModeGuard
{
    public const string Header = "X-Droblet-Child";

    private static readonly (string Method, string Pattern)[] Allowed =
    [
        ("GET", "v1/config"),
        ("POST", "v1/auth/refresh"),
        ("GET", "v1/tenant/profile"),
        ("POST", "v1/tenant/item/upload-url"),
        ("POST", "v1/tenant/kids/pin/verify"),
    ];

    public static RouteHandlerBuilder ParentOnly(this RouteHandlerBuilder builder) => builder.WithMetadata(new ParentOnlyMetadata());

    public static RouteHandlerBuilder AddChildModeGuard(this RouteHandlerBuilder builder)
    {
        builder.Add(endpointBuilder =>
        {
            var pattern = (endpointBuilder as RouteEndpointBuilder)?.RoutePattern.RawText;
            var parentOnly = endpointBuilder.Metadata.OfType<ParentOnlyMetadata>().Any();
            endpointBuilder.FilterFactories.Insert(0, (_, next) => async context =>
            {
                var http = context.HttpContext;
                if (!http.Request.Headers.TryGetValue(Header, out var values) || values.ToString() is not { Length: > 0 } childId)
                    return await next(context);
                return Decide(http.Request.Method, pattern, parentOnly, childId, http.Request.RouteValues.TryGetValue("childId", out var v) ? v?.ToString() : null) is { } code
                    ? TeenGuard.Problem(StatusCodes.Status403Forbidden, code)
                    : await next(context);
            });
        });
        return builder;
    }

    /// <summary>Null = allowed in child mode; otherwise the error code.</summary>
    public static string? Decide(string method, string? pattern, bool parentOnly, string headerChildId, string? routeChildId)
    {
        if (Allowed.Any(a => string.Equals(a.Method, method, StringComparison.OrdinalIgnoreCase) && a.Pattern == pattern))
            return null;
        if (pattern is null || !pattern.StartsWith("v1/tenant/kids/", StringComparison.Ordinal) && pattern != "v1/tenant/kids")
            return ErrorCodes.ChildModeRestricted;
        if (parentOnly)
            return ErrorCodes.ParentOnly;
        // Only the child's own profile.
        return routeChildId is not null && routeChildId == headerChildId ? null : ErrorCodes.ChildModeRestricted;
    }
}
