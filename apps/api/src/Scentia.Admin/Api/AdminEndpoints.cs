using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Routing;
using Scentia.Admin.Application;
using Scentia.Admin.Infrastructure;
using Scentia.Contracts;

namespace Scentia.Admin.Api;

/// <summary>
/// Everything under /api/v1/admin needs the admin policy (an architecture test enforces it), is rate limited and never cached.
/// </summary>
public static class AdminEndpoints
{
    public const string RateLimitPolicy = "admin";

    public sealed record PasswordRequest(string? Password);

    private const long ImportMaxBody = 1_200_000; // a 1 MiB file plus the form fields
    private const long MaxCsvBytes = 1024 * 1024;

    private static readonly Dictionary<string, string> ImportMessages = new()
    {
        ["file"] = "Send one CSV file of at most 1 MB.",
        ["encoding"] = "The file must be UTF-8 text.",
        ["label"] = "The label needs 1 to 28 lowercase letters, digits or dashes.",
        ["empty"] = "The file has no rows.",
        ["too_large"] = "Send one CSV file of at most 1 MB.",
        ["control_chars"] = "The file has control characters, which are not allowed.",
        ["quotes"] = "A quote in the file is never closed.",
        ["header"] = "The first line must name the columns: name and brand, and optionally year, licence, author, sourceUrl, photoUrl.",
        ["too_many_rows"] = "A file can have at most 2000 rows.",
    };

    private static IResult ImportError(string code) =>
        Results.ValidationProblem(new Dictionary<string, string[]> { ["file"] = [ImportMessages.GetValueOrDefault(code, ImportMessages["file"])] });

    public sealed record StatusRequest(string? Status);

    public sealed record SellerStatusRequest(string? Status, string? Password);

    public sealed record InvitationRequest(int? Count, int? Days, string? Note);

    public sealed record FeedRequest(string? Url, bool? Enabled, string? Password);

    public sealed record ConfirmMatchRequest(string? VariantId, string? Password);

    public sealed record HistoryRequest(bool? Keep, string? Password);

    public sealed record NoteRequest(string? Note, string? Password);

    public sealed record MergeRequest(string? IntoId);

    public sealed record ModerationRequest(string? Reason, string? Password);

    private static IResult Outcome(ReviewOutcome outcome) => outcome switch
    {
        ReviewOutcome.Ok => Results.NoContent(),
        ReviewOutcome.NotFound => Results.NotFound(),
        ReviewOutcome.SameRecord => Results.Problem(statusCode: 400, title: "A record cannot be merged into itself."),
        _ => Results.Problem(statusCode: 409, title: "That change is not allowed."),
    };

    public static IEndpointRouteBuilder MapAdminEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/admin").RequireAuthorization(AdminModule.Policy).RequireRateLimiting(RateLimitPolicy)
            .AddEndpointFilter(async (context, next) =>
            {
                context.HttpContext.Response.Headers.CacheControl = "no-store";
                return await next(context);
            });

        // Lets the web app ask "am I an admin?" without loading data. Anyone else gets the standard 401/403.
        group.MapGet("/whoami", () => Results.NoContent());

        group.MapGet("/dashboard", async (AdminService admin, CancellationToken ct) => Results.Ok(await admin.GetDashboardAsync(ct)));

        group.MapGet("/fragrances", async (string? query, string? status, int? page, AdminService admin, CancellationToken ct) =>
            Results.Ok(await admin.SearchFragrancesAsync(query, status, page ?? 1, ct)));

        group.MapGet("/fragrances/{id}", async (string id, AdminService admin, CancellationToken ct) =>
            ValidId(id) && await admin.GetFragranceAsync(id, ct) is { } f ? Results.Ok(f) : Results.NotFound());

        group.MapPost("/fragrances/{id}/hide", (string id, ClaimsPrincipal user, AdminService admin, CancellationToken ct) => SetHidden(id, true, user, admin, ct));
        group.MapPost("/fragrances/{id}/unhide", (string id, ClaimsPrincipal user, AdminService admin, CancellationToken ct) => SetHidden(id, false, user, admin, ct));

        group.MapPut("/fragrances/{id}", async (string id, FragranceEdit? edit, ClaimsPrincipal user, AdminService admin, CancellationToken ct) =>
        {
            if (!ValidId(id) || !TryAdmin(user, out var adminId)) return Results.NotFound();
            if (edit is null) return Results.Problem(statusCode: 400, title: "A body is required.");
            var result = await admin.EditFragranceAsync(adminId, id, edit, ct);
            if (!result.Found) return Results.NotFound();
            return result.Errors.Count > 0
                ? Results.Problem(statusCode: 400, title: "The changes are not valid.", extensions: new Dictionary<string, object?> { ["errors"] = result.Errors })
                : Results.Ok(new { changed = result.Changes.Select(c => c.Field) });
        });

        group.MapGet("/catalog/quality", async (AdminService admin, CancellationToken ct) => Results.Ok(await admin.CatalogQualityAsync(ct)));

        group.MapPost("/catalog/migrate-v2", async (ClaimsPrincipal user, AdminService admin, CancellationToken ct) =>
            TryAdmin(user, out var adminId) ? Results.Ok(await admin.MigrateCatalogToV2Async(adminId, ct)) : Results.Unauthorized());

        group.MapGet("/review", async (string? status, int? page, AdminService admin, CancellationToken ct) =>
            Results.Ok(await admin.ListReviewAsync(status ?? "draft", page ?? 1, ct)));

        group.MapPost("/review/{id}/status", async (string id, StatusRequest? body, ClaimsPrincipal user, AdminService admin, CancellationToken ct) =>
            !ValidId(id) || !TryAdmin(user, out var adminId) || body?.Status is null ? Results.NotFound()
                : Outcome(await admin.SetReviewStatusAsync(adminId, id, body.Status, ct)));

        group.MapPost("/review/{id}/merge", async (string id, MergeRequest? body, ClaimsPrincipal user, AdminService admin, CancellationToken ct) =>
            !ValidId(id) || body?.IntoId is not { } into || !ValidId(into) || !TryAdmin(user, out var adminId) ? Results.NotFound()
                : Outcome(await admin.MergeFragrancesAsync(adminId, id, into, ct)));

        group.MapGet("/users", async (string? query, int? page, AdminService admin, CancellationToken ct) =>
            Results.Ok(await admin.SearchUsersAsync(query, page ?? 1, ct)));

        group.MapGet("/users/{id:guid}", async (Guid id, ClaimsPrincipal user, AdminService admin, CancellationToken ct) =>
            TryAdmin(user, out var adminId) && await admin.GetUserAsync(adminId, id, ct) is { } detail ? Results.Ok(detail) : Results.NotFound());

        group.MapPost("/users/{id:guid}/lock", (Guid id, PasswordRequest? body, ClaimsPrincipal user, AdminService admin, CancellationToken ct) =>
            Protected(user, ct, a => admin.LockAsync(a, id, body?.Password, ct)));
        group.MapPost("/users/{id:guid}/unlock", (Guid id, PasswordRequest? body, ClaimsPrincipal user, AdminService admin, CancellationToken ct) =>
            Protected(user, ct, a => admin.UnlockAsync(a, id, body?.Password, ct)));
        group.MapPost("/users/{id:guid}/reset-two-factor", (Guid id, PasswordRequest? body, ClaimsPrincipal user, AdminService admin, CancellationToken ct) =>
            Protected(user, ct, a => admin.ResetTwoFactorAsync(a, id, body?.Password, ct)));
        group.MapPost("/users/{id:guid}/sign-out", (Guid id, PasswordRequest? body, ClaimsPrincipal user, AdminService admin, CancellationToken ct) =>
            Protected(user, ct, a => admin.SignOutAsync(a, id, body?.Password, ct)));

        group.MapGet("/moderation", async (string? view, int? page, AdminService admin, CancellationToken ct) =>
            Results.Ok(await admin.ListModerationAsync(view ?? "pending", page ?? 1, ct)));

        group.MapPost("/moderation/{id:guid}/{action}", async (Guid id, string action, ModerationRequest? body, ClaimsPrincipal user, AdminService admin, CancellationToken ct) =>
        {
            if (!TryAdmin(user, out var adminId)) return Results.Unauthorized();
            if (!ModerationActions.Known(action)) return Results.NotFound();
            var (guard, outcome) = await admin.ModerateAsync(adminId, id, action, body?.Reason, body?.Password, ct);
            if (guard == GuardResult.WrongPassword) return Results.Problem(statusCode: 403, title: "The password is not correct.");
            return outcome switch
            {
                ModerationOutcome.Ok => Results.NoContent(),
                ModerationOutcome.NotFound => Results.NotFound(),
                ModerationOutcome.InvalidReason => Results.Problem(statusCode: 400, title: "A reason category is required."),
                _ => Results.Problem(statusCode: 409, title: "That change is not allowed for this review."),
            };
        });

        group.MapGet("/sellers", async (AdminService admin, CancellationToken ct) => Results.Ok(await admin.ListSellersAsync(ct)));

        group.MapPost("/sellers", async (SellerInput? body, ClaimsPrincipal user, AdminService admin, CancellationToken ct) =>
        {
            if (!TryAdmin(user, out var adminId)) return Results.Unauthorized();
            var result = await admin.CreateSellerAsync(adminId, body ?? new SellerInput(null, null, null), ct);
            return result.Ok ? Results.Ok(new { id = result.Id }) : Results.ValidationProblem(result.Errors.ToDictionary(e => e, _ => new[] { "Invalid." }));
        });

        group.MapPost("/sellers/{id}/status", (string id, SellerStatusRequest? body, ClaimsPrincipal user, AdminService admin, CancellationToken ct) =>
            Protected(user, ct, a => admin.SetSellerStatusAsync(a, id, body?.Status ?? "", body?.Password, ct)));

        group.MapGet("/invitations", async (AdminService admin, CancellationToken ct) => Results.Ok(await admin.ListInvitationsAsync(ct)));

        group.MapPost("/invitations", async (InvitationRequest? body, ClaimsPrincipal user, AdminService admin, CancellationToken ct) =>
        {
            if (!TryAdmin(user, out var adminId)) return Results.Unauthorized();
            if (body?.Count is not (>= 1 and <= 50) || body.Days is not (>= 1 and <= 60)) return Results.ValidationProblem(new Dictionary<string, string[]> { ["count"] = ["Use 1 to 50 codes for 1 to 60 days."] });
            return Results.Ok(await admin.CreateInvitationsAsync(adminId, body.Count.Value, body.Days.Value, body.Note, ct));
        });

        group.MapGet("/feeds", async (AdminService admin, CancellationToken ct) => Results.Ok(await admin.ListFeedsAsync(ct)));

        group.MapPut("/sellers/{id}/feed", async (string id, FeedRequest? body, ClaimsPrincipal user, AdminService admin, CancellationToken ct) =>
        {
            if (!TryAdmin(user, out var adminId)) return Results.Unauthorized();
            var (guard, result) = await admin.SaveFeedAsync(adminId, id, body?.Url, body?.Enabled ?? false, body?.Password, ct);
            if (guard == GuardResult.WrongPassword) return Results.Problem(statusCode: 403, title: "The password is not correct.");
            if (result.Ok) return Results.NoContent();
            return result.Errors.Count == 0 ? Results.NotFound() : Results.ValidationProblem(result.Errors.ToDictionary(e => e, _ => new[] { "Invalid." }));
        });

        // F7 follow-up: rows we could not match exactly wait here for a human. Every decision needs the admin's password again.
        group.MapGet("/matches", async (string? status, string? sellerId, AdminService admin, CancellationToken ct) =>
            (status is not null && status is not ("pending" or "confirmed" or "rejected" or "expired")) || sellerId is { Length: > 100 }
                ? Results.ValidationProblem(new Dictionary<string, string[]> { ["status"] = ["Use pending, confirmed, rejected or expired."] })
                : Results.Ok(await admin.ListMatchesAsync(status, sellerId, ct)));

        group.MapPost("/matches/{id:guid}/confirm", async (Guid id, ConfirmMatchRequest? body, ClaimsPrincipal user, AdminService admin, CancellationToken ct) =>
        {
            if (!TryAdmin(user, out var adminId)) return Results.Unauthorized();
            var (guard, outcome) = await admin.ConfirmMatchAsync(adminId, id, body?.VariantId, body?.Password, ct);
            return MatchResult(guard, outcome);
        });

        group.MapPost("/matches/{id:guid}/reject", async (Guid id, PasswordRequest? body, ClaimsPrincipal user, AdminService admin, CancellationToken ct) =>
        {
            if (!TryAdmin(user, out var adminId)) return Results.Unauthorized();
            var (guard, outcome) = await admin.RejectMatchAsync(adminId, id, body?.Password, ct);
            return MatchResult(guard, outcome);
        });

        group.MapPost("/matches/{id:guid}/reopen", async (Guid id, PasswordRequest? body, ClaimsPrincipal user, AdminService admin, CancellationToken ct) =>
        {
            if (!TryAdmin(user, out var adminId)) return Results.Unauthorized();
            var (guard, outcome) = await admin.ReopenMatchAsync(adminId, id, body?.Password, ct);
            return MatchResult(guard, outcome);
        });

        // Open-data import queue: records from Wikidata and Commons wait here; approving needs the admin's password again.
        group.MapGet("/catalog-staging", async (string? status, int? page, AdminService admin, CancellationToken ct) =>
            (status is not null && status is not ("pending" or "approved" or "rejected")) || page is < 1 or > 10_000
                ? Results.ValidationProblem(new Dictionary<string, string[]> { ["status"] = ["Use pending, approved or rejected, and page 1 to 10000."] })
                : Results.Ok(await admin.ListStagingAsync(status, page ?? 1, ct)));

        // CSV a sender gave with permission. Multipart: file, label, password and (for rows marked "permission") permission=true. Rows only reach the queue as pending.
        group.MapPost("/catalog-staging/import", async (HttpRequest request, ClaimsPrincipal user, AdminService admin, CancellationToken ct) =>
        {
            if (!TryAdmin(user, out var adminId)) return Results.Unauthorized();
            if (!request.HasFormContentType) return Results.Problem(statusCode: 415, title: "Send the file as a form (multipart).");
            // The global limit is 64 KB; this route alone takes a CSV up to 1 MB, only after the admin policy passed.
            if (request.HttpContext.Features.Get<IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } limit) limit.MaxRequestBodySize = ImportMaxBody;
            if (request.ContentLength is > ImportMaxBody) return Results.Problem(statusCode: 413, title: "The file is too large.");
            IFormCollection form;
            try
            {
                form = await request.ReadFormAsync(ct);
            }
            catch (Exception ex) when (ex is InvalidDataException or BadHttpRequestException or IOException)
            {
                return Results.Problem(statusCode: 400, title: "The form could not be read.");
            }

            if (form.Files.Count != 1 || form.Files[0].Length is 0 or > MaxCsvBytes) return ImportError("file");
            string csv;
            await using (var stream = form.Files[0].OpenReadStream())
            using (var reader = new StreamReader(stream, new System.Text.UTF8Encoding(false, true)))
            {
                try
                {
                    csv = await reader.ReadToEndAsync(ct);
                }
                catch (System.Text.DecoderFallbackException)
                {
                    return ImportError("encoding");
                }
            }

            var (guard, result) = await admin.ImportStagingAsync(adminId, form["label"].ToString(), csv, form["permission"].ToString() == "true", form["password"].ToString(), ct);
            if (guard == GuardResult.WrongPassword) return Results.Problem(statusCode: 403, title: "The password is not correct.");
            return result.Accepted ? Results.Ok(result) : ImportError(result.Error ?? "file");
        });

        group.MapPost("/catalog-staging/{id:guid}/approve", async (Guid id, PasswordRequest? body, ClaimsPrincipal user, AdminService admin, CancellationToken ct) =>
        {
            if (!TryAdmin(user, out var adminId)) return Results.Unauthorized();
            var (guard, decision) = await admin.ApproveStagingAsync(adminId, id, body?.Password, ct);
            return guard == GuardResult.WrongPassword ? Results.Problem(statusCode: 403, title: "The password is not correct.")
                : decision.Outcome switch
                {
                    StagingOutcome.Ok => Results.Ok(new { fragranceId = decision.FragranceId }),
                    StagingOutcome.NotFound => Results.NotFound(),
                    _ => Results.Problem(statusCode: 409, title: "That change is not allowed for this row."),
                };
        });

        group.MapPost("/catalog-staging/{id:guid}/reject", async (Guid id, PasswordRequest? body, ClaimsPrincipal user, AdminService admin, CancellationToken ct) =>
        {
            if (!TryAdmin(user, out var adminId)) return Results.Unauthorized();
            var (guard, decision) = await admin.RejectStagingAsync(adminId, id, body?.Password, ct);
            return guard == GuardResult.WrongPassword ? Results.Problem(statusCode: 403, title: "The password is not correct.")
                : decision.Outcome switch
                {
                    StagingOutcome.Ok => Results.NoContent(),
                    StagingOutcome.NotFound => Results.NotFound(),
                    _ => Results.Problem(statusCode: 409, title: "That change is not allowed for this row."),
                };
        });

        group.MapGet("/feed-matches", async (AdminService admin, CancellationToken ct) => Results.Ok(await admin.ListFeedMatchesAsync(ct)));

        group.MapDelete("/feed-matches/{id:guid}", (Guid id, [Microsoft.AspNetCore.Mvc.FromBody] PasswordRequest? body, ClaimsPrincipal user, AdminService admin, CancellationToken ct) =>
            Protected(user, ct, a => admin.RevokeFeedMatchAsync(a, id, body?.Password, ct)));

        group.MapPut("/sellers/{id}/history", async (string id, HistoryRequest? body, ClaimsPrincipal user, AdminService admin, CancellationToken ct) =>
        {
            if (!TryAdmin(user, out var adminId)) return Results.Unauthorized();
            if (body?.Keep is null || id.Length is 0 or > 100) return Results.ValidationProblem(new Dictionary<string, string[]> { ["keep"] = ["Use true or false."] });
            var (guard, outcome) = await admin.SetSellerHistoryAsync(adminId, id, body.Keep.Value, body.Password, ct);
            return MatchResult(guard, outcome);
        });

        group.MapPut("/sellers/{id}/note", async (string id, NoteRequest? body, ClaimsPrincipal user, AdminService admin, CancellationToken ct) =>
        {
            if (!TryAdmin(user, out var adminId)) return Results.Unauthorized();
            if (id.Length is 0 or > 100) return Results.NotFound();
            var (guard, outcome) = await admin.SetSellerNoteAsync(adminId, id, body?.Note, body?.Password, ct);
            return MatchResult(guard, outcome);
        });

        group.MapGet("/fragrances/{id}/price-points", async (string id, AdminService admin, CancellationToken ct) =>
            ValidId(id) ? Results.Ok(await admin.ListPricePointsAsync(id, ct)) : Results.NotFound());

        group.MapPost("/offers/points/{id}/retract", (string id, PasswordRequest? body, ClaimsPrincipal user, AdminService admin, CancellationToken ct) =>
            !long.TryParse(id, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var pointId) ? Task.FromResult(TryAdmin(user, out _) ? Results.NotFound() : Results.Unauthorized())
            : Protected(user, ct, a => admin.RetractPricePointAsync(a, pointId, body?.Password, ct)));

        group.MapGet("/fragrances/{id}/offers", async (string id, AdminService admin, CancellationToken ct) =>
            ValidId(id) && await admin.GetOffersAsync(id, ct) is { } offers ? Results.Ok(offers) : Results.NotFound());

        group.MapPut("/offers", async (OfferInput? body, ClaimsPrincipal user, AdminService admin, CancellationToken ct) =>
        {
            if (!TryAdmin(user, out var adminId)) return Results.Unauthorized();
            var result = await admin.SaveOfferAsync(adminId, body ?? new OfferInput(null, null, null, null, null, null, null), ct);
            if (!result.Found) return Results.NotFound();
            return result.Ok ? Results.Ok(new { id = result.Id }) : Results.ValidationProblem(result.Errors.ToDictionary(e => e, _ => new[] { "Invalid." }));
        });

        group.MapDelete("/offers/{id}", async (string id, ClaimsPrincipal user, AdminService admin, CancellationToken ct) =>
            !TryAdmin(user, out var adminId) ? Results.Unauthorized()
            : id.Length is > 0 and <= 100 && await admin.RemoveOfferAsync(adminId, id, ct) ? Results.NoContent() : Results.NotFound());

        group.MapGet("/audit", async (int? page, AdminService admin, CancellationToken ct) => Results.Ok(await admin.ListAuditAsync(page ?? 1, ct)));

        return app;
    }

    private static async Task<IResult> SetHidden(string id, bool hidden, ClaimsPrincipal user, AdminService admin, CancellationToken ct) =>
        ValidId(id) && TryAdmin(user, out var adminId) && await admin.SetFragranceHiddenAsync(adminId, id, hidden, ct) ? Results.NoContent() : Results.NotFound();

    private static IResult MatchResult(GuardResult guard, MatchOutcome outcome) =>
        guard == GuardResult.WrongPassword ? Results.Problem(statusCode: 403, title: "The password is not correct.")
        : outcome switch
        {
            MatchOutcome.Ok => Results.NoContent(),
            MatchOutcome.NotFound => Results.NotFound(),
            MatchOutcome.Invalid => Results.Problem(statusCode: 400, title: "That choice is not valid for this row."),
            _ => Results.Problem(statusCode: 409, title: "That change is not allowed for this row."),
        };

    private static async Task<IResult> Protected(ClaimsPrincipal user, CancellationToken ct, Func<Guid, Task<GuardResult>> run)
    {
        if (!TryAdmin(user, out var adminId)) return Results.Unauthorized();
        return await run(adminId) switch
        {
            GuardResult.Ok => Results.NoContent(),
            GuardResult.NotFound => Results.NotFound(),
            GuardResult.WrongPassword => Results.Problem(statusCode: 403, title: "The password is not correct."),
            _ => Results.Problem(statusCode: 409, title: "Admins cannot be changed here."),
        };
    }

    private static bool ValidId(string id) => id.Length is > 0 and <= 200 && id.All(c => c is (>= 'a' and <= 'z') or (>= '0' and <= '9') or '-');

    private static bool TryAdmin(ClaimsPrincipal user, out Guid id) => Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out id);
}
