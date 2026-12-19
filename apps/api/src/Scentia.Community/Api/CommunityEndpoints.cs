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

    public sealed record NicknameRequest(string? Nickname);

    public sealed record ReviewRequest(string? Text, string[]? Chips);

    public sealed record ReportRequest(string? TargetType, Guid? TargetId, string? Reason, string? Note);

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

        app.MapGet("/api/v1/me/nickname", async (ClaimsPrincipal user, ReviewService reviews, HttpContext http, CancellationToken ct) =>
        {
            if (!TryId(user, out var userId)) return Results.Unauthorized();
            http.Response.Headers.CacheControl = "no-store";
            return Results.Ok(new { nickname = await reviews.GetNicknameAsync(userId, ct) });
        }).RequireRateLimiting(RateLimitPolicy);

        app.MapPut("/api/v1/me/nickname", async (NicknameRequest? body, ClaimsPrincipal user, ReviewService reviews, HttpContext http, CancellationToken ct) =>
        {
            if (!TryId(user, out var userId)) return Results.Unauthorized();
            http.Response.Headers.CacheControl = "no-store";
            return await reviews.SetNicknameAsync(userId, body?.Nickname, ct) switch
            {
                NicknameOutcome.Ok => Results.Ok(new { nickname = await reviews.GetNicknameAsync(userId, ct) }),
                NicknameOutcome.Invalid => Results.Problem(statusCode: 400, title: "Use 3 to 24 letters, digits, dots, dashes or underscores, with at least one letter."),
                NicknameOutcome.Taken => Results.Problem(statusCode: 409, title: "That nickname is taken."),
                _ => Results.Problem(statusCode: 409, title: "A nickname can be changed once a month."),
            };
        }).RequireRateLimiting(RateLimitPolicy);

        app.MapGet("/api/v1/fragrances/{id}/reviews", async (string id, int? page, ReviewService reviews, HttpContext http, CancellationToken ct) =>
        {
            if (!ValidId(id)) return Results.NotFound();
            var result = await reviews.ListPublishedAsync(id, page ?? 1, ct);
            if (result is null) return Results.NotFound();
            http.Response.Headers.CacheControl = "public, max-age=60";
            return Results.Ok(result);
        }).AllowAnonymous().RequireRateLimiting(PublicPolicy);

        app.MapGet("/api/v1/me/fragrances/{id}/review", async (string id, ClaimsPrincipal user, ReviewService reviews, HttpContext http, CancellationToken ct) =>
        {
            if (!TryId(user, out var userId)) return Results.Unauthorized();
            if (!ValidId(id)) return Results.NotFound();
            http.Response.Headers.CacheControl = "no-store";
            return Results.Ok(new { review = await reviews.GetMyReviewAsync(userId, id, ct) });
        }).RequireRateLimiting(RateLimitPolicy);

        app.MapPut("/api/v1/fragrances/{id}/review", async (string id, ReviewRequest? body, ClaimsPrincipal user, ReviewService reviews, HttpContext http, CancellationToken ct) =>
        {
            if (!TryId(user, out var userId)) return Results.Unauthorized();
            if (!ValidId(id)) return Results.NotFound();
            http.Response.Headers.CacheControl = "no-store";
            var (outcome, review) = await reviews.SetReviewAsync(userId, id, body?.Text, body?.Chips, ct);
            return outcome switch
            {
                ReviewWriteOutcome.Ok => Results.Ok(new { review }),
                ReviewWriteOutcome.UnknownFragrance => Results.NotFound(),
                ReviewWriteOutcome.TooShort => Results.Problem(statusCode: 400, title: "A review needs at least 20 characters."),
                ReviewWriteOutcome.TooLong => Results.Problem(statusCode: 400, title: "A review can have at most 1500 characters."),
                ReviewWriteOutcome.Markup => Results.Problem(statusCode: 400, title: "Reviews are plain text: no < or > characters."),
                ReviewWriteOutcome.Link => Results.Problem(statusCode: 400, title: "Links and addresses are not allowed in reviews."),
                ReviewWriteOutcome.Blocked => Results.Problem(statusCode: 400, title: "This text cannot be published."),
                ReviewWriteOutcome.InvalidChips => Results.Problem(statusCode: 400, title: "Unknown tag."),
                ReviewWriteOutcome.NoNickname => Results.Problem(statusCode: 409, title: "Choose a nickname first."),
                ReviewWriteOutcome.NoRating => Results.Problem(statusCode: 409, title: "Rate the fragrance first."),
                ReviewWriteOutcome.AccountTooNew => Results.Problem(statusCode: 409, title: "New accounts can write reviews after 24 hours."),
                ReviewWriteOutcome.DailyLimit => Results.Problem(statusCode: 429, title: "You wrote enough new reviews for today."),
                ReviewWriteOutcome.Hidden => Results.Problem(statusCode: 409, title: "A moderator hid this review. You can delete it."),
                _ => Results.Problem(statusCode: 409, title: "Please try again."),
            };
        }).RequireRateLimiting(RateLimitPolicy);

        app.MapDelete("/api/v1/fragrances/{id}/review", async (string id, ClaimsPrincipal user, ReviewService reviews, HttpContext http, CancellationToken ct) =>
        {
            if (!TryId(user, out var userId)) return Results.Unauthorized();
            if (!ValidId(id)) return Results.NotFound();
            http.Response.Headers.CacheControl = "no-store";
            await reviews.RemoveReviewAsync(userId, id, ct);
            return Results.NoContent();
        }).RequireRateLimiting(RateLimitPolicy);

        app.MapPost("/api/v1/reports", async (ReportRequest? body, ClaimsPrincipal user, ReviewService reviews, HttpContext http, CancellationToken ct) =>
        {
            if (!TryId(user, out var userId)) return Results.Unauthorized();
            http.Response.Headers.CacheControl = "no-store";
            if (body is null || body.TargetType != "review" || body.TargetId is null) return Results.Problem(statusCode: 400, title: "Only reviews can be reported.");
            return await reviews.ReportAsync(userId, body.TargetId.Value, body.Reason, body.Note, ct) switch
            {
                ReportOutcome.Ok => Results.NoContent(),
                ReportOutcome.InvalidReason => Results.Problem(statusCode: 400, title: "Choose a reason (spam, abuse, offtopic, personal, other); a note has at most 200 characters."),
                ReportOutcome.NotFound => Results.NotFound(),
                ReportOutcome.OwnReview => Results.Problem(statusCode: 409, title: "You cannot report your own review."),
                _ => Results.Problem(statusCode: 409, title: "You already reported this."),
            };
        }).RequireRateLimiting(RateLimitPolicy);

        return app;
    }

    // Same shape as catalog ids (lowercase letters, digits, dashes); anything else is not a fragrance.
    private static bool ValidId(string id) => id.Length is > 0 and <= 200 && id.All(c => c is (>= 'a' and <= 'z') or (>= '0' and <= '9') or '-');

    private static bool TryId(ClaimsPrincipal user, out Guid id) => Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out id);
}
