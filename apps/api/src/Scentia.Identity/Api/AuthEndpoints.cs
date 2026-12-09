using System.Net.Mail;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Scentia.Identity.Application;

namespace Scentia.Identity.Api;

public sealed record RegisterRequest(string? Email, string? Password, string? DisplayName);

public sealed record ConfirmEmailRequest(Guid UserId, string? Token);

public static class AuthEndpoints
{
    public const string RateLimitPolicy = "auth";

    private const string GenericAccepted = "If the address can be used, we sent an e-mail with the next steps.";

    public static IEndpointRouteBuilder MapAuthEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/auth").RequireRateLimiting(RateLimitPolicy);

        group.MapPost("/register", async (RegisterRequest request, RegistrationService service, CancellationToken ct) =>
        {
            var problems = Validate(request);
            if (problems.Count > 0)
            {
                return Results.ValidationProblem(problems);
            }

            var result = await service.RegisterAsync(request.Email!, request.Password!, request.DisplayName!, ct);
            if (!result.IsAccepted)
            {
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["password"] = [.. result.PasswordErrors] });
            }

            return Results.Json(new { message = GenericAccepted }, statusCode: StatusCodes.Status202Accepted);
        }).AllowAnonymous();

        group.MapPost("/confirm-email", async (ConfirmEmailRequest request, RegistrationService service) =>
        {
            var confirmed = !string.IsNullOrWhiteSpace(request.Token)
                && request.Token.Length <= 2048
                && await service.ConfirmEmailAsync(request.UserId, request.Token);

            // One answer for unknown user, bad token and expired token.
            return confirmed
                ? Results.NoContent()
                : Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: "The link is invalid or has expired.");
        }).AllowAnonymous();

        return app;
    }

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

        // Upper bound protects the hasher from huge inputs; the real policy lives in Identity.
        if (string.IsNullOrEmpty(request.Password) || request.Password.Length > 128)
        {
            problems["password"] = ["Use a password of 12 to 128 characters."];
        }

        return problems;
    }
}
