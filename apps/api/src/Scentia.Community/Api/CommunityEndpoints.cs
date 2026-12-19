using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Scentia.Community.Application;

namespace Scentia.Community.Api;

/// <summary>Reading the public summary is anonymous; rating is signed in only and always about the caller's own rating.</summary>
public static class CommunityEndpoints
{
    public const string RateLimitPolicy = "me";
    public const string PublicPolicy = "public";

    public sealed record RatingRequest(int? Stars);

    public static IEndpointRouteBuilder MapCommunityEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/v1/fragrances/{id}/community", async (string id, CommunityService community, HttpContext http, CancellationToken ct) =>
        {
            if (!ValidId(id)) return Results.NotFound();
            var summary = await community.GetSummaryAsync(id, ct);
            if (summary is null) return Results.NotFound();
            http.Response.Headers.CacheControl = "public, max-age=60";
            return Results.Ok(summary);
        }).AllowAnonymous().RequireRateLimiting(PublicPolicy);

        app.MapGet("/api/v1/me/fragrances/{id}/rating", async (string id, ClaimsPrincipal user, CommunityService community, HttpContext http, CancellationToken ct) =>
        {
            if (!TryId(user, out var userId)) return Results.Unauthorized();
            if (!ValidId(id)) return Results.NotFound();
            http.Response.Headers.CacheControl = "no-store";
            return Results.Ok(new { fragranceId = id, stars = await community.GetMyRatingAsync(userId, id, ct) });
        }).RequireRateLimiting(RateLimitPolicy);

        app.MapPut("/api/v1/fragrances/{id}/rating", async (string id, RatingRequest? body, ClaimsPrincipal user, CommunityService community, HttpContext http, CancellationToken ct) =>
        {
            if (!TryId(user, out var userId)) return Results.Unauthorized();
            if (!ValidId(id)) return Results.NotFound();
            http.Response.Headers.CacheControl = "no-store";
            var result = await community.SetRatingAsync(userId, id, body?.Stars ?? 0, ct);
            return result.Reason switch
            {
                null => Results.Ok(await community.GetSummaryAsync(id, ct)),
                RatingRejection.InvalidStars => Results.Problem(statusCode: 400, title: "Stars must be a whole number from 1 to 5."),
                RatingRejection.UnknownFragrance => Results.NotFound(),
                _ => Results.Problem(statusCode: 409, title: "New accounts can rate after 24 hours."),
            };
        }).RequireRateLimiting(RateLimitPolicy);

        app.MapDelete("/api/v1/fragrances/{id}/rating", async (string id, ClaimsPrincipal user, CommunityService community, HttpContext http, CancellationToken ct) =>
        {
            if (!TryId(user, out var userId)) return Results.Unauthorized();
            if (!ValidId(id)) return Results.NotFound();
            http.Response.Headers.CacheControl = "no-store";
            await community.RemoveRatingAsync(userId, id, ct);
            return Results.NoContent();
        }).RequireRateLimiting(RateLimitPolicy);

        return app;
    }

    // Same shape as catalog ids (lowercase letters, digits, dashes); anything else is not a fragrance.
    private static bool ValidId(string id) => id.Length is > 0 and <= 200 && id.All(c => c is (>= 'a' and <= 'z') or (>= '0' and <= '9') or '-');

    private static bool TryId(ClaimsPrincipal user, out Guid id) => Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out id);
}
