using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Scentia.Referrals.Application;
using Scentia.Referrals.Domain;

namespace Scentia.Referrals.Api;

/// <summary>Signed in only (deny-by-default policy); every call is about the caller's own code and redemption.</summary>
public static class ReferralEndpoints
{
    public const string RateLimitPolicy = "me";
    public const string RedeemPolicy = "redeem";

    public sealed record RedeemRequest(string? Code);

    public static IEndpointRouteBuilder MapReferralEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/v1/me/referral", async (ClaimsPrincipal user, ReferralService referrals, HttpContext http, CancellationToken ct) =>
        {
            if (!TryId(user, out var id)) return Results.Unauthorized();
            http.Response.Headers.CacheControl = "no-store";
            return Results.Ok(await referrals.GetAsync(id, ct));
        }).RequireRateLimiting(RateLimitPolicy);

        app.MapPost("/api/v1/me/referral/redeem", async (RedeemRequest? body, ClaimsPrincipal user, ReferralService referrals, HttpContext http, CancellationToken ct) =>
        {
            if (!TryId(user, out var id)) return Results.Unauthorized();
            http.Response.Headers.CacheControl = "no-store";
            var result = await referrals.RedeemAsync(id, body?.Code, ct);
            return result.Reason switch
            {
                null => Results.Ok(await referrals.GetAsync(id, ct)),
                RedeemRejection.NotFound => Results.Problem(statusCode: 404, title: "This invite code does not exist."),
                RedeemRejection.OwnCode => Results.Problem(statusCode: 409, title: "You cannot use your own invite code."),
                RedeemRejection.AlreadyRedeemed => Results.Problem(statusCode: 409, title: "You have already used an invite code."),
                RedeemRejection.AccountTooOld => Results.Problem(statusCode: 409, title: "Invite codes only work for accounts less than 7 days old."),
                _ => Results.Problem(statusCode: 409, title: "This invite code has reached its limit."),
            };
        }).RequireRateLimiting(RedeemPolicy);

        return app;
    }

    private static bool TryId(ClaimsPrincipal user, out Guid id) =>
        Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out id);
}
