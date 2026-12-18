using System.Security.Claims;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Scentia.Library.Application;

namespace Scentia.Library.Api;

/// <summary>Everything here needs a signed-in user (the deny-by-default policy) and only ever touches that user's rows.</summary>
public static partial class LibraryEndpoints
{
    public const string RateLimitPolicy = "me";

    public sealed record QuizRequest(IReadOnlyList<string>? Answers);

    [GeneratedRegex("^[a-z0-9-]{1,200}$")]
    private static partial Regex IdPattern();

    public static IEndpointRouteBuilder MapLibraryEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/me").RequireRateLimiting(RateLimitPolicy);

        group.MapGet("/favorites", async (ClaimsPrincipal user, LibraryService library, CancellationToken ct) =>
        {
            if (!TryId(user, out var id)) return Results.Unauthorized();
            var (items, limit) = await library.ListFavoritesAsync(id, ct);
            return Results.Ok(new { items, limit = limit == int.MaxValue ? (int?)null : limit });
        });

        group.MapPut("/favorites/{fragranceId}", async (string fragranceId, ClaimsPrincipal user, LibraryService library, CancellationToken ct) =>
        {
            if (!TryId(user, out var id)) return Results.Unauthorized();
            if (!IdPattern().IsMatch(fragranceId)) return Results.NotFound();
            return await library.SaveFavoriteAsync(id, fragranceId, ct) switch
            {
                SaveFavoriteOutcome.NotFound => Results.NotFound(),
                SaveFavoriteOutcome.LimitReached => Results.Problem(
                    statusCode: StatusCodes.Status409Conflict, title: "Your plan's favorites limit is reached."),
                _ => Results.NoContent(),
            };
        });

        group.MapDelete("/favorites/{fragranceId}", async (string fragranceId, ClaimsPrincipal user, LibraryService library, CancellationToken ct) =>
        {
            if (!TryId(user, out var id)) return Results.Unauthorized();
            if (!IdPattern().IsMatch(fragranceId)) return Results.NotFound();
            await library.RemoveFavoriteAsync(id, fragranceId, ct);
            return Results.NoContent();
        });

        group.MapGet("/history", async (ClaimsPrincipal user, LibraryService library, CancellationToken ct) =>
            TryId(user, out var id) ? Results.Ok(new { items = await library.ListHistoryAsync(id, ct) }) : Results.Unauthorized());

        group.MapDelete("/history/{entryId:guid}", async (Guid entryId, ClaimsPrincipal user, LibraryService library, CancellationToken ct) =>
        {
            if (!TryId(user, out var id)) return Results.Unauthorized();
            return await library.DeleteHistoryAsync(id, entryId, ct) ? Results.NoContent() : Results.NotFound();
        });

        group.MapDelete("/history", async (ClaimsPrincipal user, LibraryService library, CancellationToken ct) =>
        {
            if (!TryId(user, out var id)) return Results.Unauthorized();
            await library.ClearHistoryAsync(id, ct);
            return Results.NoContent();
        });

        // F4: the stored taste profile. Reading is open to every signed-in user (it says whether saving is allowed); saving needs a paid plan.
        group.MapGet("/taste", async (ClaimsPrincipal user, TasteService taste, CancellationToken ct) =>
            TryId(user, out var id) ? Results.Ok(await taste.GetAsync(id, ct)) : Results.Unauthorized());

        group.MapPut("/taste", async (TasteInput? input, ClaimsPrincipal user, TasteService taste, CancellationToken ct) =>
        {
            if (!TryId(user, out var id)) return Results.Unauthorized();
            if (input is null) return Results.Problem(statusCode: 400, title: "A body is required.");
            var (outcome, errors) = await taste.SaveAsync(id, input, ct);
            return outcome switch
            {
                SaveTasteOutcome.PlanRequired => Results.Problem(statusCode: 403, title: "A paid plan is needed to save a taste profile.", extensions: new Dictionary<string, object?> { ["code"] = "plan_required" }),
                SaveTasteOutcome.Invalid => Results.Problem(statusCode: 400, title: "The taste profile is not valid.", extensions: new Dictionary<string, object?> { ["errors"] = errors }),
                _ => Results.NoContent(),
            };
        });

        // Easy mode: answers in, suggested profile out. Nothing is stored, so every signed-in user may use it.
        group.MapPost("/taste/quiz", (QuizRequest? body, ClaimsPrincipal user) =>
        {
            if (!TryId(user, out _)) return Results.Unauthorized();
            var (suggestion, error) = TasteQuiz.Suggest(body?.Answers);
            return suggestion is null ? Results.Problem(statusCode: 400, title: error) : Results.Ok(suggestion);
        });

        group.MapDelete("/taste", async (ClaimsPrincipal user, TasteService taste, CancellationToken ct) =>
        {
            if (!TryId(user, out var id)) return Results.Unauthorized();
            await taste.DeleteAsync(id, ct);
            return Results.NoContent();
        });

        group.MapGet("/usage", async (ClaimsPrincipal user, LibraryService library, CancellationToken ct) =>
            TryId(user, out var id) ? Results.Ok(await library.GetUsageAsync(id, ct)) : Results.Unauthorized());

        return app;
    }

    private static bool TryId(ClaimsPrincipal user, out Guid id) =>
        Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out id);
}
