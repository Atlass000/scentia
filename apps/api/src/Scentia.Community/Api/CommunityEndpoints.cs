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

    public sealed record CollectionRequest(string? Name, string? Description, bool? IsPublic);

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

        app.MapGet("/api/v1/rankings", async (string? kind, string? family, string? brand, int? page, RankingService rankings, HttpContext http, CancellationToken ct) =>
        {
            // Fixed parameters only: kind from an allow list, filters short plain text, page a small number.
            if (!RankingKinds.Valid(kind) || !ValidFilter(family) || !ValidFilter(brand)) return Results.Problem(statusCode: 400, title: "Unknown ranking or filter.");
            http.Response.Headers.CacheControl = "public, max-age=300";
            return Results.Ok(await rankings.GetAsync(kind!, string.IsNullOrWhiteSpace(family) ? null : family, string.IsNullOrWhiteSpace(brand) ? null : brand, page ?? 1, ct));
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
            if (body is null || body.TargetType is not ("review" or "collection") || body.TargetId is null) return Results.Problem(statusCode: 400, title: "Only reviews and public collections can be reported.");
            return await reviews.ReportAsync(userId, body.TargetType, body.TargetId.Value, body.Reason, body.Note, ct) switch
            {
                ReportOutcome.Ok => Results.NoContent(),
                ReportOutcome.InvalidReason => Results.Problem(statusCode: 400, title: "Choose a reason (spam, abuse, offtopic, personal, other); a note has at most 200 characters."),
                ReportOutcome.NotFound => Results.NotFound(),
                ReportOutcome.OwnReview => Results.Problem(statusCode: 409, title: "You cannot report your own review."),
                _ => Results.Problem(statusCode: 409, title: "You already reported this."),
            };
        }).RequireRateLimiting(RateLimitPolicy);

        MapCollections(app);
        return app;
    }

    private static IResult CollectionProblem(CollectionOutcome outcome) => outcome switch
    {
        CollectionOutcome.NotFound or CollectionOutcome.UnknownFragrance => Results.NotFound(),
        CollectionOutcome.InvalidName => Results.Problem(statusCode: 400, title: "A name needs 2 to 60 plain characters, without links."),
        CollectionOutcome.InvalidDescription => Results.Problem(statusCode: 400, title: "A description has at most 300 plain characters, without links."),
        CollectionOutcome.LimitReached => Results.Problem(statusCode: 409, title: "You reached the number of collections your plan allows."),
        CollectionOutcome.NeedsNickname => Results.Problem(statusCode: 409, title: "Choose a nickname before sharing a collection."),
        CollectionOutcome.AccountTooNew => Results.Problem(statusCode: 409, title: "New accounts can share collections after 24 hours."),
        CollectionOutcome.Hidden => Results.Problem(statusCode: 409, title: "A moderator hid this collection. You can delete it."),
        CollectionOutcome.Full => Results.Problem(statusCode: 409, title: "A collection holds at most 100 fragrances."),
        _ => Results.NoContent(),
    };

    private static void MapCollections(IEndpointRouteBuilder app)
    {
        app.MapGet("/api/v1/collections/{id:guid}", async (Guid id, CollectionService collections, HttpContext http, CancellationToken ct) =>
        {
            if (await collections.GetPublicAsync(id, ct) is not { } view) return Results.NotFound();
            http.Response.Headers.CacheControl = "public, max-age=60";
            return Results.Ok(view);
        }).AllowAnonymous().RequireRateLimiting(PublicPolicy);

        app.MapGet("/api/v1/me/collections", async (ClaimsPrincipal user, CollectionService collections, HttpContext http, CancellationToken ct) =>
        {
            if (!TryId(user, out var userId)) return Results.Unauthorized();
            http.Response.Headers.CacheControl = "no-store";
            return Results.Ok(new { items = await collections.ListMineAsync(userId, ct) });
        }).RequireRateLimiting(RateLimitPolicy);

        app.MapPost("/api/v1/me/collections", async (CollectionRequest? body, ClaimsPrincipal user, CollectionService collections, HttpContext http, CancellationToken ct) =>
        {
            if (!TryId(user, out var userId)) return Results.Unauthorized();
            http.Response.Headers.CacheControl = "no-store";
            var (outcome, id) = await collections.CreateAsync(userId, body?.Name, body?.Description, body?.IsPublic ?? false, ct);
            return outcome == CollectionOutcome.Ok ? Results.Ok(new { id }) : CollectionProblem(outcome);
        }).RequireRateLimiting(RateLimitPolicy);

        app.MapGet("/api/v1/me/collections/{id:guid}", async (Guid id, ClaimsPrincipal user, CollectionService collections, HttpContext http, CancellationToken ct) =>
        {
            if (!TryId(user, out var userId)) return Results.Unauthorized();
            http.Response.Headers.CacheControl = "no-store";
            return await collections.GetMineAsync(userId, id, ct) is { } view ? Results.Ok(view) : Results.NotFound();
        }).RequireRateLimiting(RateLimitPolicy);

        app.MapPut("/api/v1/me/collections/{id:guid}", async (Guid id, CollectionRequest? body, ClaimsPrincipal user, CollectionService collections, HttpContext http, CancellationToken ct) =>
        {
            if (!TryId(user, out var userId)) return Results.Unauthorized();
            http.Response.Headers.CacheControl = "no-store";
            return CollectionProblem(await collections.UpdateAsync(userId, id, body?.Name, body?.Description, body?.IsPublic ?? false, ct));
        }).RequireRateLimiting(RateLimitPolicy);

        app.MapDelete("/api/v1/me/collections/{id:guid}", async (Guid id, ClaimsPrincipal user, CollectionService collections, HttpContext http, CancellationToken ct) =>
        {
            if (!TryId(user, out var userId)) return Results.Unauthorized();
            http.Response.Headers.CacheControl = "no-store";
            return await collections.DeleteAsync(userId, id, ct) ? Results.NoContent() : Results.NotFound();
        }).RequireRateLimiting(RateLimitPolicy);

        app.MapPut("/api/v1/me/collections/{id:guid}/items/{fragranceId}", async (Guid id, string fragranceId, ClaimsPrincipal user, CollectionService collections, HttpContext http, CancellationToken ct) =>
        {
            if (!TryId(user, out var userId)) return Results.Unauthorized();
            if (!ValidId(fragranceId)) return Results.NotFound();
            http.Response.Headers.CacheControl = "no-store";
            return CollectionProblem(await collections.AddItemAsync(userId, id, fragranceId, ct));
        }).RequireRateLimiting(RateLimitPolicy);

        app.MapDelete("/api/v1/me/collections/{id:guid}/items/{fragranceId}", async (Guid id, string fragranceId, ClaimsPrincipal user, CollectionService collections, HttpContext http, CancellationToken ct) =>
        {
            if (!TryId(user, out var userId)) return Results.Unauthorized();
            if (!ValidId(fragranceId)) return Results.NotFound();
            http.Response.Headers.CacheControl = "no-store";
            return await collections.RemoveItemAsync(userId, id, fragranceId, ct) ? Results.NoContent() : Results.NotFound();
        }).RequireRateLimiting(RateLimitPolicy);
    }

    // Same shape as catalog ids (lowercase letters, digits, dashes); anything else is not a fragrance.
    private static bool ValidId(string id) => id.Length is > 0 and <= 200 && id.All(c => c is (>= 'a' and <= 'z') or (>= '0' and <= '9') or '-');

    private static bool ValidFilter(string? value) => value is null || (value.Length <= 60 && value.All(c => char.IsAsciiLetterOrDigit(c) || c is ' ' or '-' or '_'));

    private static bool TryId(ClaimsPrincipal user, out Guid id) => Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out id);
}
