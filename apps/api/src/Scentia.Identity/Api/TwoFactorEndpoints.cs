using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Routing;
using Scentia.Identity.Application;
using Scentia.Identity.Domain;

namespace Scentia.Identity.Api;

public sealed record TwoFactorCodeRequest(string? Code);

public sealed record TwoFactorVerifyRequest(string? Code, string? RecoveryCode);

public sealed record RecoveryCodesRequest(string? Password);

/// <summary>
/// The second step of sign-in. Before it is done the visitor holds only a short-lived "pending" cookie (set after the
/// right password), which these endpoints require. The real session cookie is issued only when they succeed.
/// </summary>
public static class TwoFactorEndpoints
{
    /// <summary>Policy that accepts only the pending sign-in cookie.</summary>
    public const string PendingPolicy = "pending-two-factor";

    public static IEndpointRouteBuilder MapTwoFactorEndpoints(this IEndpointRouteBuilder app)
    {
        var pending = app.MapGroup("/api/v1/auth/two-factor")
            .RequireRateLimiting(AuthEndpoints.RateLimitPolicy)
            .RequireAuthorization(PendingPolicy);

        pending.MapGet("/", async (SignInManager<AppUser> signIn) =>
            await signIn.GetTwoFactorAuthenticationUserAsync() is { } user
                ? Results.Ok(new { state = user.TwoFactorEnabled ? "verify" : "setup" })
                : Expired());

        pending.MapPost("/setup", async (SignInManager<AppUser> signIn, TwoFactorService service) =>
        {
            if (await signIn.GetTwoFactorAuthenticationUserAsync() is not { } user) return Expired();
            return await service.BeginSetupAsync(user) is { } setup
                ? Results.Ok(setup)
                : Results.Problem(statusCode: StatusCodes.Status409Conflict, title: "Two-step sign-in is already set up.");
        });

        pending.MapPost("/enable", async (TwoFactorCodeRequest? body, SignInManager<AppUser> signIn, TwoFactorService service, LoginService login, HttpContext http, CancellationToken ct) =>
        {
            if (await signIn.GetTwoFactorAuthenticationUserAsync() is not { } user) return Expired();
            var recovery = await service.EnableAsync(user, body?.Code, ClientOf(http), ct);
            if (recovery is null) return WrongCode();
            var summary = await login.CompleteAsync(user, ClientOf(http), ct, "two-factor-setup");
            return Results.Ok(new { user = summary, recoveryCodes = recovery });
        });

        pending.MapPost("/verify", async (TwoFactorVerifyRequest? body, SignInManager<AppUser> signIn, TwoFactorService service, LoginService login, HttpContext http, CancellationToken ct) =>
        {
            if (await signIn.GetTwoFactorAuthenticationUserAsync() is not { } user) return Expired();
            if (string.IsNullOrWhiteSpace(body?.Code) && string.IsNullOrWhiteSpace(body?.RecoveryCode)) return WrongCode();
            if (await service.VerifyAsync(user, Clip(body?.Code), Clip(body?.RecoveryCode), ClientOf(http), ct) != SecondFactorOutcome.Done) return WrongCode();
            var summary = await login.CompleteAsync(user, ClientOf(http), ct, "two-factor");
            return Results.Ok(new { user = summary });
        });

        var me = app.MapGroup("/api/v1/me/two-factor").RequireRateLimiting(AuthEndpoints.SignedInReadPolicy);

        me.MapGet("/", async (ClaimsPrincipal principal, Microsoft.AspNetCore.Identity.UserManager<AppUser> users, TwoFactorService service, CancellationToken ct) =>
            await users.GetUserAsync(principal) is { } user
                ? Results.Ok(new { enabled = user.TwoFactorEnabled, recoveryCodesLeft = await service.RecoveryCodesLeftAsync(user.Id, ct) })
                : Results.Unauthorized());

        me.MapPost("/recovery-codes", async (RecoveryCodesRequest? body, ClaimsPrincipal principal, Microsoft.AspNetCore.Identity.UserManager<AppUser> users, TwoFactorService service, HttpContext http, CancellationToken ct) =>
        {
            if (await users.GetUserAsync(principal) is not { } user) return Results.Unauthorized();
            if (string.IsNullOrEmpty(body?.Password) || body.Password.Length > 128) return Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: "The password is not correct.");
            var fresh = await service.RegenerateRecoveryCodesAsync(user, body.Password, ClientOf(http), ct);
            return fresh is null
                ? Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: "The password is not correct.")
                : Results.Ok(new { recoveryCodes = fresh });
        });

        return app;
    }

    private static string? Clip(string? value) => value is { Length: > 64 } ? value[..64] : value;

    private static ClientInfo ClientOf(HttpContext http) =>
        new(http.Connection.RemoteIpAddress?.ToString(), http.Request.Headers.UserAgent.ToString() is { Length: > 0 } ua ? ua[..Math.Min(ua.Length, 256)] : null);

    private static IResult Expired() => Results.Problem(
        statusCode: StatusCodes.Status401Unauthorized, title: "The sign-in step has expired. Sign in again.");

    private static IResult WrongCode() => Results.Problem(
        statusCode: StatusCodes.Status401Unauthorized, title: "The code is not correct, or the account is temporarily locked.");
}
