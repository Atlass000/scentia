using System.Net.Mail;
using System.Security.Claims;
using Microsoft.Extensions.Configuration;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Scentia.Identity.Application;

namespace Scentia.Identity.Api;

public sealed record RegisterRequest(
    string? Email, string? DisplayName, string? DateOfBirth, bool? AgeConfirmed, bool? TermsAccepted, bool? MarketingOptIn,
    string? HumanToken = null, string? InviteCode = null);

public sealed record ConfirmEmailRequest(Guid UserId, string? Token, string? Password);

public sealed record LoginRequest(string? Email, string? Password);

public sealed record ForgotPasswordRequest(string? Email);

public sealed record ResetPasswordRequest(Guid UserId, string? Token, string? NewPassword);

public sealed record ChangePasswordRequest(string? CurrentPassword, string? NewPassword);

public sealed record DeleteAccountRequest(string? Password);

public sealed record UnsubscribeRequest(string? Token);

public sealed record MarketingChoice(bool? OptIn);

public static class AuthEndpoints
{
    public const string RateLimitPolicy = "auth";

    /// <summary>Generous per-address limit for signed-in reads; the host defines the policy (same name in the Library module).</summary>
    public const string SignedInReadPolicy = "me";

    private const string GenericAccepted = "If the address can be used, we sent an e-mail with the next steps.";

    public static IEndpointRouteBuilder MapAuthEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/auth").RequireRateLimiting(RateLimitPolicy);

        group.MapPost("/register", async (RegisterRequest request, RegistrationService service, IInvitationGate invitations, IHumanCheck humanCheck, Microsoft.Extensions.Configuration.IConfiguration configuration, CancellationToken ct) =>
        {
            if (!await humanCheck.VerifyAsync(request.HumanToken, ct))
            {
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["humanToken"] = ["Could not confirm that you are a person. Please try again."] });
            }

            var problems = Validate(request);
            if (problems.Count == 0 && DisposableEmail.IsBlocked(request.Email!.Trim(), configuration.GetSection("Security:BlockedEmailDomains").GetChildren().Select(c => c.Value ?? string.Empty).ToArray()))
            {
                problems["email"] = ["Use a permanent e-mail address. Temporary mailbox services are not accepted."];
            }

            // Checked for every address, new or not, so the answer never shows whether an address is registered.
            if (problems.Count == 0 && invitations.Required && !await invitations.IsUsableAsync(request.InviteCode, ct))
            {
                problems["inviteCode"] = ["This invitation code is not valid. It may be wrong, used already, or expired."];
            }

            if (problems.Count > 0)
            {
                return Results.ValidationProblem(problems);
            }

            var dateOfBirth = DateOnly.ParseExact(request.DateOfBirth!, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
            if (!await service.RegisterAsync(request.Email!, request.DisplayName!, new RegistrationConsent(dateOfBirth, request.MarketingOptIn == true), ct, request.InviteCode))
            {
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["inviteCode"] = ["This invitation code is not valid. It may be wrong, used already, or expired."] });
            }

            return Results.Json(new { message = GenericAccepted }, statusCode: StatusCodes.Status202Accepted);
        }).AllowAnonymous();

        // Tells the sign-up page whether it must ask for an invitation code (closed pilot).
        group.MapGet("/pilot", (IInvitationGate invitations, IConfiguration config) =>
        {
            // The feedback address is a setting, never in git. Anything that does not look like one address is ignored.
            var feedback = config["Pilot:FeedbackEmail"]?.Trim();
            if (feedback is null || feedback.Length > 120 || !System.Text.RegularExpressions.Regex.IsMatch(feedback, @"^[^@\s<>"",;]+@[^@\s<>"",;]+\.[^@\s<>"",;]+$")) feedback = null;
            return Results.Json(new { inviteRequired = invitations.Required, feedbackEmail = feedback });
        }).AllowAnonymous();

        group.MapPost("/confirm-email", async (ConfirmEmailRequest request, RegistrationService service, HttpContext http, CancellationToken ct) =>
        {
            if (string.IsNullOrWhiteSpace(request.Token) || request.Token.Length > 2048)
            {
                return InvalidLink();
            }

            if (string.IsNullOrEmpty(request.Password) || request.Password.Length > 128)
            {
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["password"] = ["Use a password of 12 to 128 characters."] });
            }

            var result = await service.ConfirmEmailAsync(request.UserId, request.Token, request.Password, ClientOf(http), ct);
            return result.Outcome switch
            {
                PasswordOutcome.Done => Results.NoContent(),
                PasswordOutcome.WeakPassword => Results.ValidationProblem(new Dictionary<string, string[]> { ["password"] = [.. result.Errors] }),
                _ => InvalidLink(),
            };
        }).AllowAnonymous();

        group.MapPost("/login", async (LoginRequest request, LoginService service, HttpContext http, CancellationToken ct) =>
        {
            if (string.IsNullOrWhiteSpace(request.Email) || request.Email.Length > 254
                || string.IsNullOrEmpty(request.Password) || request.Password.Length > 128)
            {
                return InvalidLogin();
            }

            var result = await service.LoginAsync(request.Email, request.Password, ClientOf(http), ct);
            return result switch
            {
                null => InvalidLogin(),
                { Next: LoginNext.Done } => Results.Ok(result.User),
                { Next: LoginNext.VerifyTwoFactor } => Results.Ok(new { twoFactor = "verify" }),
                _ => Results.Ok(new { twoFactor = "setup" }),
            };
        }).AllowAnonymous();

        group.MapPost("/logout", async (ClaimsPrincipal principal, LoginService service, HttpContext http, CancellationToken ct) =>
        {
            if (Guid.TryParse(principal.FindFirstValue(ClaimTypes.NameIdentifier), out var id))
            {
                await service.LogoutAsync(id, ClientOf(http), ct);
            }

            return Results.NoContent();
        });

        group.MapPost("/forgot-password", async (ForgotPasswordRequest request, AccountService service, HttpContext http, CancellationToken ct) =>
        {
            if (!string.IsNullOrWhiteSpace(request.Email) && request.Email.Length <= 254)
            {
                await service.RequestPasswordResetAsync(request.Email, ClientOf(http), ct);
            }

            return Results.Json(new { message = GenericAccepted }, statusCode: StatusCodes.Status202Accepted);
        }).AllowAnonymous();

        group.MapPost("/reset-password", async (ResetPasswordRequest request, AccountService service, HttpContext http, CancellationToken ct) =>
        {
            if (string.IsNullOrWhiteSpace(request.Token) || request.Token.Length > 2048)
            {
                return InvalidLink();
            }

            if (string.IsNullOrEmpty(request.NewPassword) || request.NewPassword.Length > 128)
            {
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["newPassword"] = ["Use a password of 12 to 128 characters."] });
            }

            var result = await service.ResetPasswordAsync(request.UserId, request.Token, request.NewPassword, ClientOf(http), ct);
            return result.Outcome switch
            {
                PasswordOutcome.Done => Results.NoContent(),
                PasswordOutcome.WeakPassword => Results.ValidationProblem(new Dictionary<string, string[]> { ["newPassword"] = [.. result.Errors] }),
                _ => InvalidLink(),
            };
        }).AllowAnonymous();

        group.MapPost("/change-password", async (ChangePasswordRequest request, ClaimsPrincipal principal, AccountService service, HttpContext http, CancellationToken ct) =>
        {
            if (string.IsNullOrEmpty(request.CurrentPassword) || request.CurrentPassword.Length > 128
                || string.IsNullOrEmpty(request.NewPassword) || request.NewPassword.Length > 128
                || !TryUserId(principal, out var id))
            {
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["newPassword"] = ["Use a password of 12 to 128 characters."] });
            }

            var result = await service.ChangePasswordAsync(id, request.CurrentPassword, request.NewPassword, ClientOf(http), ct);
            return result.Outcome switch
            {
                PasswordOutcome.Done => Results.NoContent(),
                PasswordOutcome.WeakPassword => Results.ValidationProblem(new Dictionary<string, string[]> { ["newPassword"] = [.. result.Errors] }),
                _ => Results.Problem(statusCode: StatusCodes.Status403Forbidden, title: "The current password is not correct."),
            };
        });

        app.MapDelete("/api/v1/me", async ([Microsoft.AspNetCore.Mvc.FromBody] DeleteAccountRequest request, ClaimsPrincipal principal, AccountService service, HttpContext http, CancellationToken ct) =>
        {
            if (string.IsNullOrEmpty(request.Password) || request.Password.Length > 128 || !TryUserId(principal, out var id)
                || !await service.DeleteAccountAsync(id, request.Password, ClientOf(http), ct))
            {
                return Results.Problem(statusCode: StatusCodes.Status403Forbidden, title: "The password is not correct.");
            }

            return Results.NoContent();
        }).RequireRateLimiting(RateLimitPolicy);

        app.MapGet("/api/v1/me/export", async (ClaimsPrincipal principal, ExportService export, HttpContext http, CancellationToken ct) =>
        {
            if (!TryUserId(principal, out var id))
            {
                return Results.Unauthorized();
            }

            var data = await export.ExportAsync(id, ct);
            http.Response.Headers.ContentDisposition = "attachment; filename=\"scentia-my-data.json\"";
            return Results.Json(data);
        }).RequireRateLimiting(RateLimitPolicy);

        app.MapGet("/api/v1/me", async (ClaimsPrincipal principal, Microsoft.AspNetCore.Identity.UserManager<Scentia.Identity.Domain.AppUser> users) =>
        {
            var user = await users.GetUserAsync(principal);
            return user is null
                ? Results.Unauthorized()
                : Results.Ok(new UserSummary(user.Id, user.Email!, user.DisplayName));
        }).RequireRateLimiting(SignedInReadPolicy);

        // One-click unsubscribe (RFC 8058): the mail provider POSTs here with the token in the query string and no cookie.
        // Authenticity comes from the signed token alone.
        app.MapPost("/api/v1/marketing/unsubscribe", async (string? token, MarketingService marketing, HttpContext http, CancellationToken ct) =>
        {
            // The token is in the query for one-click posts from mail providers (form body, ignored) or in a JSON body from our page.
            if (string.IsNullOrEmpty(token) && http.Request.HasJsonContentType())
            {
                token = (await http.Request.ReadFromJsonAsync<UnsubscribeRequest>(ct))?.Token;
            }

            return await marketing.UnsubscribeAsync(token ?? string.Empty, ClientOf(http), ct)
                ? Results.Ok(new { message = "You are unsubscribed." })
                : InvalidLink();
        }).AllowAnonymous().RequireRateLimiting(RateLimitPolicy);

        app.MapGet("/api/v1/me/marketing", async (ClaimsPrincipal principal, MarketingService marketing) =>
            TryUserId(principal, out var id) && await marketing.GetAsync(id) is { } optIn
                ? Results.Ok(new { optIn })
                : Results.Unauthorized()).RequireRateLimiting(SignedInReadPolicy);

        app.MapPut("/api/v1/me/marketing", async (MarketingChoice? body, ClaimsPrincipal principal, MarketingService marketing, HttpContext http, CancellationToken ct) =>
        {
            if (!TryUserId(principal, out var id)) return Results.Unauthorized();
            if (body?.OptIn is null) return Results.ValidationProblem(new Dictionary<string, string[]> { ["optIn"] = ["Choose yes or no."] });
            return await marketing.SetAsync(id, body.OptIn.Value, ClientOf(http), ct) ? Results.Ok(new { optIn = body.OptIn.Value }) : Results.Unauthorized();
        }).RequireRateLimiting(SignedInReadPolicy);

        app.MapTwoFactorEndpoints();

        return app;
    }

    private static bool TryUserId(ClaimsPrincipal principal, out Guid id) =>
        Guid.TryParse(principal.FindFirstValue(ClaimTypes.NameIdentifier), out id);

    private static IResult InvalidLink() => Results.Problem(
        statusCode: StatusCodes.Status400BadRequest, title: "The link is invalid or has expired.");

    private static IResult InvalidLogin() => Results.Problem(
        statusCode: StatusCodes.Status401Unauthorized,
        title: "Invalid e-mail or password, or the account is temporarily locked.");

    private static ClientInfo ClientOf(HttpContext http) =>
        new(http.Connection.RemoteIpAddress?.ToString(), http.Request.Headers.UserAgent.ToString() is { Length: > 0 } ua ? ua[..Math.Min(ua.Length, 256)] : null);

    private static Dictionary<string, string[]> Validate(RegisterRequest request)
    {
        var problems = new Dictionary<string, string[]>();

        var email = request.Email?.Trim();
        if (string.IsNullOrEmpty(email) || email.Length > 254
            || !MailAddress.TryCreate(email, out var parsed) || parsed.Address != email)
        {
            problems["email"] = ["Enter a valid e-mail address."];
        }

        var name = request.DisplayName?.Trim();
        if (string.IsNullOrEmpty(name) || name.Length > 100)
        {
            problems["displayName"] = ["Enter a name of up to 100 characters."];
        }

        if (request.AgeConfirmed != true)
        {
            problems["ageConfirmed"] = ["Confirm that you are 18 or older."];
        }

        if (request.TermsAccepted != true)
        {
            problems["termsAccepted"] = ["Accept the terms and the privacy policy to create an account."];
        }

        if (!DateOnly.TryParseExact(request.DateOfBirth, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.None, out var birth)
            || birth > DateOnly.FromDateTime(DateTime.UtcNow) || birth < new DateOnly(1900, 1, 1))
        {
            problems["dateOfBirth"] = ["Enter your date of birth."];
        }
        else if (!IsAdult(birth, DateOnly.FromDateTime(DateTime.UtcNow)))
        {
            problems["dateOfBirth"] = ["You must be 18 or older to use Scentia."];
        }

        return problems;
    }

    /// <summary>True when the person has had their 18th birthday on or before <paramref name="today"/>.</summary>
    public static bool IsAdult(DateOnly birth, DateOnly today) => birth.AddYears(Domain.LegalVersions.MinimumAge) <= today;
}
