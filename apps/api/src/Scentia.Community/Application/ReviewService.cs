using Microsoft.Extensions.Options;
using Scentia.Community.Domain;
using Scentia.Contracts;

namespace Scentia.Community.Application;

public enum NicknameOutcome { Ok, Invalid, Taken, TooSoon }

public enum ReviewWriteOutcome { Ok, NoNickname, NoRating, InvalidChips, TooShort, TooLong, Markup, Link, Blocked, AccountTooNew, DailyLimit, Hidden, UnknownFragrance, Conflict }

public sealed record ReviewView(string FragranceId, string Text, string[] Chips, string Status, string? Reason, DateTimeOffset UpdatedAt);

public sealed record ReviewPage(IReadOnlyList<PublicReview> Items, int Page, int PageSize, int Total);

public enum ReportOutcome { Ok, InvalidReason, NotFound, OwnReview, Duplicate }

/// <summary>Nicknames, reviews and reports. Ratings stay in <see cref="CommunityService"/>.</summary>
public sealed class ReviewService(ICommunityStore store, IFragranceLookup catalog, IAccountAge ages, IAccountAges reporterAges, IOptions<CommunityOptions> options, TimeProvider clock)
{
    public const int PageSize = 10;

    public async Task<string?> GetNicknameAsync(Guid userId, CancellationToken ct) => (await store.GetNicknameAsync(userId, ct))?.Value;

    public async Task<NicknameOutcome> SetNicknameAsync(Guid userId, string? raw, CancellationToken ct)
    {
        if (!NicknameRules.Valid(raw, out var nickname)) return NicknameOutcome.Invalid;
        var now = clock.GetUtcNow();
        var current = await store.GetNicknameAsync(userId, ct);
        var changedAt = now;
        if (current is not null)
        {
            if (current.Value == nickname) return NicknameOutcome.Ok;
            if (NicknameRules.Normalize(current.Value) == NicknameRules.Normalize(nickname)) changedAt = current.ChangedAt; // capitalisation only
            else if (now - current.ChangedAt < TimeSpan.FromDays(options.Value.NicknameChangeDays)) return NicknameOutcome.TooSoon;
        }

        return await store.SaveNicknameAsync(userId, nickname, changedAt, ct) ? NicknameOutcome.Ok : NicknameOutcome.Taken;
    }

    public async Task<ReviewView?> GetMyReviewAsync(Guid userId, string fragranceId, CancellationToken ct) =>
        await store.GetReviewAsync(userId, fragranceId, ct) is { } r ? new ReviewView(r.FragranceId, r.Text, r.Chips, r.Status, r.Reason, r.UpdatedAt) : null;

    public async Task<(ReviewWriteOutcome Outcome, ReviewView? Review)> SetReviewAsync(Guid userId, string fragranceId, string? text, IEnumerable<string>? chips, CancellationToken ct)
    {
        var problem = ReviewRules.CheckText(text, out var clean);
        if (problem != ReviewRules.TextProblem.None)
        {
            return (problem switch
            {
                ReviewRules.TextProblem.TooShort => ReviewWriteOutcome.TooShort,
                ReviewRules.TextProblem.TooLong => ReviewWriteOutcome.TooLong,
                ReviewRules.TextProblem.Markup => ReviewWriteOutcome.Markup,
                ReviewRules.TextProblem.Link => ReviewWriteOutcome.Link,
                _ => ReviewWriteOutcome.Blocked,
            }, null);
        }

        if (ReviewRules.CheckChips(chips) is not { } validChips) return (ReviewWriteOutcome.InvalidChips, null);
        if (!(await catalog.GetSummariesAsync([fragranceId], ct)).ContainsKey(fragranceId)) return (ReviewWriteOutcome.UnknownFragrance, null);

        var now = clock.GetUtcNow();
        var created = await ages.GetCreatedAtAsync(userId, ct);
        if (created is null || now - created.Value < TimeSpan.FromHours(options.Value.MinAccountAgeHours)) return (ReviewWriteOutcome.AccountTooNew, null);
        if (await store.GetNicknameAsync(userId, ct) is null) return (ReviewWriteOutcome.NoNickname, null);
        if (await store.GetRatingAsync(userId, fragranceId, ct) is null) return (ReviewWriteOutcome.NoRating, null);

        var existing = await store.GetReviewAsync(userId, fragranceId, ct);
        if (existing?.Status == ReviewStatus.Hidden) return (ReviewWriteOutcome.Hidden, null);
        if (existing is null && await store.CountReviewsCreatedSinceAsync(userId, now.AddHours(-24), ct) >= options.Value.MaxNewReviewsPerDay) return (ReviewWriteOutcome.DailyLimit, null);

        // An edit goes through the same gate again, so an approved review cannot be swapped for something else without a look.
        var approved = await store.CountPublishedReviewsAsync(userId, ct) - (existing?.Status == ReviewStatus.Published ? 1 : 0);
        var review = existing ?? new Review { Id = Guid.NewGuid(), UserId = userId, FragranceId = fragranceId, CreatedAt = now };
        review.Text = clean;
        review.Chips = validChips;
        review.Reason = null;
        review.UpdatedAt = now;
        review.Status = approved >= options.Value.HeldReviews ? ReviewStatus.Published : ReviewStatus.Pending;

        if (!await store.SaveReviewAsync(review, ct)) return (ReviewWriteOutcome.Conflict, null);
        return (ReviewWriteOutcome.Ok, new ReviewView(review.FragranceId, review.Text, review.Chips, review.Status, review.Reason, review.UpdatedAt));
    }

    public Task<bool> RemoveReviewAsync(Guid userId, string fragranceId, CancellationToken ct) => store.DeleteReviewAsync(userId, fragranceId, ct);

    /// <summary>Null when the fragrance is unknown.</summary>
    public async Task<ReviewPage?> ListPublishedAsync(string fragranceId, int page, CancellationToken ct)
    {
        if (!(await catalog.GetSummariesAsync([fragranceId], ct)).ContainsKey(fragranceId)) return null;
        var p = Math.Clamp(page, 1, 1000);
        var (items, total) = await store.ListPublishedAsync(fragranceId, p, PageSize, ct);
        return new ReviewPage(items, p, PageSize, total);
    }

    public async Task<ReportOutcome> ReportAsync(Guid userId, string targetType, Guid targetId, string? reason, string? note, CancellationToken ct)
    {
        if (reason is null || !ReviewRules.ReasonCategories.Contains(reason)) return ReportOutcome.InvalidReason;
        var cleanNote = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        if (cleanNote is { Length: > ReviewRules.MaxNoteLength }) return ReportOutcome.InvalidReason;
        Guid owner;
        if (targetType == "collection")
        {
            if (await store.GetCollectionAsync(targetId, ct) is not { IsPublic: true, Held: false, Hidden: false } collection) return ReportOutcome.NotFound;
            owner = collection.UserId;
        }
        else
        {
            if (await store.GetReviewByIdAsync(targetId, ct) is not { Status: ReviewStatus.Published } review) return ReportOutcome.NotFound;
            owner = review.UserId;
        }

        if (owner == userId) return ReportOutcome.OwnReview;

        var added = await store.AddReportAsync(new Report
        {
            Id = Guid.NewGuid(), ReporterId = userId, TargetType = targetType, TargetId = targetId, Reason = reason, Note = cleanNote, CreatedAt = clock.GetUtcNow(),
        }, ct);
        if (!added) return ReportOutcome.Duplicate;
        await HideWhenReportedEnoughAsync(targetType, targetId, ct);
        return ReportOutcome.Ok;
    }

    public const string AutoHideReason = "auto-reports";

    /// <summary>
    /// Enough different, established accounts reported the same item: hide it until a moderator restores or confirms it.
    /// Reporters with young or missing accounts do not count, so a handful of fresh fake accounts cannot silence someone.
    /// </summary>
    private async Task HideWhenReportedEnoughAsync(string targetType, Guid targetId, CancellationToken ct)
    {
        var threshold = options.Value.AutoHideReports;
        if (threshold <= 0) return;
        var reporters = await store.GetReporterIdsAsync(targetType, targetId, ct);
        if (reporters.Count < threshold) return;
        var created = await reporterAges.GetCreatedAtAsync(reporters, ct);
        var cutoff = clock.GetUtcNow().AddDays(-options.Value.ReporterMinAgeDays);
        if (created.Count(c => c.Value <= cutoff) < threshold) return;
        if (targetType == "collection") await store.SetCollectionHiddenAsync(targetId, true, AutoHideReason, clock.GetUtcNow(), ct);
        else await store.SetReviewStatusAsync(targetId, ReviewStatus.Hidden, AutoHideReason, clock.GetUtcNow(), ct);
    }
}

/// <summary>Implements the admin port: lists what a moderator must look at and applies the decision.</summary>
public sealed class CommunityModeration(ICommunityStore store, TimeProvider clock) : ICommunityModeration
{
    public async Task<PageOf<ModerationRow>> ListAsync(string view, int page, int pageSize, CancellationToken ct)
    {
        var p = Math.Clamp(page, 1, 1000);
        var items = new List<ModerationItem>();
        int total;
        if (view == "reported")
        {
            var (reviews, reviewTotal) = await store.ListForModerationAsync("reported", p, pageSize, ct);
            var (collections, collectionTotal) = await store.ListReportedCollectionsAsync(p, pageSize, ct);
            items.AddRange(reviews);
            items.AddRange(collections);
            items = items.OrderBy(i => i.CreatedAt).Take(pageSize * 2).ToList();
            total = reviewTotal + collectionTotal;
        }
        else if (view == "hidden")
        {
            var (reviews, reviewTotal) = await store.ListForModerationAsync("hidden", p, pageSize, ct);
            var (collections, collectionTotal) = await store.ListHiddenCollectionsAsync(p, pageSize, ct);
            items.AddRange(reviews);
            items.AddRange(collections);
            items = items.OrderByDescending(i => i.CreatedAt).Take(pageSize * 2).ToList();
            total = reviewTotal + collectionTotal;
        }
        else
        {
            var (pending, pendingTotal) = await store.ListForModerationAsync("pending", p, pageSize, ct);
            var (held, heldTotal) = await store.ListHeldCollectionsAsync(p, pageSize, ct);
            items.AddRange(pending);
            items.AddRange(held);
            items = items.OrderBy(i => i.CreatedAt).Take(pageSize * 2).ToList();
            total = pendingTotal + heldTotal;
        }

        return new PageOf<ModerationRow>(
            items.Select(i => new ModerationRow(i.Kind, i.Id, i.FragranceId, i.Nickname, i.Stars, i.Text, i.Status, i.ReportCount, i.CreatedAt)).ToList(), p, pageSize, total);
    }

    public async Task<ModerationOutcome> DecideAsync(Guid id, string action, string? reason, CancellationToken ct)
    {
        var needsReason = action is ModerationActions.Reject or ModerationActions.Hide;
        var review = await store.GetReviewByIdAsync(id, ct);
        var collection = review is null ? await store.GetCollectionAsync(id, ct) : null;
        if (review is null && collection is null) return ModerationOutcome.NotFound;
        if (needsReason && (reason is null || !ReviewRules.ReasonCategories.Contains(reason))) return ModerationOutcome.InvalidReason;

        if (collection is not null)
        {
            // A public collection that is held waits for approve or reject; a live one is hidden after a report and restored again.
            if (collection.Held && collection.IsPublic && action is ModerationActions.Approve or ModerationActions.Reject)
                await store.ResolveHeldCollectionAsync(id, action == ModerationActions.Approve, action == ModerationActions.Reject ? reason : null, clock.GetUtcNow(), ct);
            else if (action == ModerationActions.Hide && collection.IsPublic && !collection.Hidden)
                await store.SetCollectionHiddenAsync(id, true, reason, clock.GetUtcNow(), ct);
            else if (action == ModerationActions.Restore && collection.Hidden)
                await store.SetCollectionHiddenAsync(id, false, null, clock.GetUtcNow(), ct);
            else
                return ModerationOutcome.InvalidTransition;
            return ModerationOutcome.Ok;
        }

        (string From, string To)? move = action switch
        {
            ModerationActions.Approve => (ReviewStatus.Pending, ReviewStatus.Published),
            ModerationActions.Reject => (ReviewStatus.Pending, ReviewStatus.Rejected),
            ModerationActions.Hide => (ReviewStatus.Published, ReviewStatus.Hidden),
            ModerationActions.Restore => (ReviewStatus.Hidden, ReviewStatus.Published),
            _ => null,
        };
        if (move is null || review!.Status != move.Value.From) return ModerationOutcome.InvalidTransition;

        await store.SetReviewStatusAsync(id, move.Value.To, needsReason ? reason : null, clock.GetUtcNow(), ct);
        return ModerationOutcome.Ok;
    }
}
