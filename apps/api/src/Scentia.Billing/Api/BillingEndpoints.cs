using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Options;
using Scentia.Billing.Application;

namespace Scentia.Billing.Api;

public static class BillingEndpoints
{
    public const string RateLimitPolicy = "me";
    public const string WebhookPolicy = "stripe-webhook";
    private const int MaxWebhookBytes = 64 * 1024;

    public sealed record CheckoutRequest(string? Plan, string? Interval, bool? AcceptedRenewalTerms);

    public static IEndpointRouteBuilder MapBillingEndpoints(this IEndpointRouteBuilder app)
    {
        // Signed-in endpoints (deny-by-default policy) that only ever touch the caller's own subscription.
        app.MapGet("/api/v1/me/subscription", async (ClaimsPrincipal user, BillingService billing, CancellationToken ct) =>
            TryId(user, out var id) ? Results.Ok(await billing.GetAsync(id, ct)) : Results.Unauthorized())
            .RequireRateLimiting(RateLimitPolicy);

        var group = app.MapGroup("/api/v1/billing").RequireRateLimiting(RateLimitPolicy);

        group.MapPost("/checkout", async (CheckoutRequest? body, ClaimsPrincipal user, BillingService billing, CancellationToken ct) =>
        {
            if (!TryId(user, out var id)) return Results.Unauthorized();

            // A paid plan renews by itself: the buyer must have seen and accepted the renewal terms next to the pay button.
            if (body?.AcceptedRenewalTerms != true)
            {
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["acceptedRenewalTerms"] = ["Accept the renewal terms to continue."] });
            }

            var result = await billing.StartCheckoutAsync(id, body?.Plan, body?.Interval, ct);
            return result.Outcome switch
            {
                CheckoutOutcome.Started => Results.Ok(new { url = result.Url }),
                CheckoutOutcome.Invalid => Results.Problem(statusCode: 400, title: "Unknown plan or interval."),
                CheckoutOutcome.NotSold => Results.Problem(statusCode: 400, title: "This plan is not on sale."),
                CheckoutOutcome.AlreadySubscribed => Results.Problem(statusCode: 409, title: "You already have a paid plan. Manage it in billing."),
                CheckoutOutcome.InProgress => Results.Problem(statusCode: 409, title: "A payment page is already open. Finish it or try again in a few minutes."),
                _ => Results.Problem(statusCode: 503, title: "Payments are not available right now."),
            };
        });

        // The user came back from the payment page without paying: allow a new attempt right away.
        group.MapPost("/checkout/leave", async (ClaimsPrincipal user, BillingService billing, CancellationToken ct) =>
        {
            if (!TryId(user, out var id)) return Results.Unauthorized();
            await billing.LeaveCheckoutAsync(id, ct);
            return Results.NoContent();
        });

        group.MapPost("/portal", async (ClaimsPrincipal user, BillingService billing, CancellationToken ct) =>
        {
            if (!TryId(user, out var id)) return Results.Unauthorized();
            return await billing.StartPortalAsync(id, ct) is { } url
                ? Results.Ok(new { url })
                : Results.Problem(statusCode: 409, title: "There is no billing account to manage yet.");
        });

        // Called by Stripe, not by a browser: no cookie, so authenticity comes from the signed payload alone.
        app.MapPost("/api/v1/billing/webhook", async (HttpContext http, StripeWebhookHandler handler, IOptions<BillingOptions> options, TimeProvider clock, CancellationToken ct) =>
        {
            var o = options.Value;
            if (string.IsNullOrEmpty(o.WebhookSecret)) return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);

            var payload = await ReadBodyAsync(http.Request, ct);
            if (payload is null) return Results.StatusCode(StatusCodes.Status413PayloadTooLarge);

            if (!WebhookSignature.Verify(payload, http.Request.Headers["Stripe-Signature"].ToString(), o.WebhookSecret, clock.GetUtcNow(),
                    TimeSpan.FromSeconds(o.WebhookToleranceSeconds)))
            {
                return Results.StatusCode(StatusCodes.Status400BadRequest);
            }

            await handler.HandleAsync(payload, ct);
            return Results.Ok();
        }).AllowAnonymous().RequireRateLimiting(WebhookPolicy);

        return app;
    }

    private static async Task<string?> ReadBodyAsync(HttpRequest request, CancellationToken ct)
    {
        var buffer = new byte[MaxWebhookBytes + 1];
        var read = 0;
        while (read < buffer.Length)
        {
            var n = await request.Body.ReadAsync(buffer.AsMemory(read), ct);
            if (n == 0) break;
            read += n;
        }

        return read > MaxWebhookBytes ? null : Encoding.UTF8.GetString(buffer, 0, read);
    }

    private static bool TryId(ClaimsPrincipal user, out Guid id) =>
        Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out id);
}
