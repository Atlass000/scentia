using Scentia.Community.Domain;

namespace Scentia.Community.Application;

public interface ICommunityStore
{
    Task<Rating?> GetRatingAsync(Guid userId, string fragranceId, CancellationToken ct);
    Task SaveRatingAsync(Guid userId, string fragranceId, int stars, DateTimeOffset now, CancellationToken ct);
    Task<bool> DeleteRatingAsync(Guid userId, string fragranceId, CancellationToken ct);
    Task<RatingTotals> GetTotalsAsync(string fragranceId, CancellationToken ct);

    Task<FragranceScore?> GetScoreAsync(string fragranceId, CancellationToken ct);

    /// <summary>Score rows that pass the minimum for <paramref name="kind"/> (top, saved, rising), best first, at most <paramref name="take"/>.</summary>
    Task<IReadOnlyList<FragranceScore>> ListScoresAsync(string kind, int take, CancellationToken ct);
    Task<IReadOnlyList<Rating>> GetUserRatingsAsync(Guid userId, CancellationToken ct);
    Task EraseUserAsync(Guid userId, CancellationToken ct);

    Task<Nickname?> GetNicknameAsync(Guid userId, CancellationToken ct);

    /// <summary>False when somebody else already uses the name (case ignored).</summary>
    Task<bool> SaveNicknameAsync(Guid userId, string value, DateTimeOffset changedAt, CancellationToken ct);

    Task<Review?> GetReviewAsync(Guid userId, string fragranceId, CancellationToken ct);

    Task<int> CountPublishedReviewsAsync(Guid userId, CancellationToken ct);

    Task<int> CountReviewsCreatedSinceAsync(Guid userId, DateTimeOffset since, CancellationToken ct);

    /// <summary>Adds or replaces the author's review of the fragrance. False when a parallel request got there first.</summary>
    Task<bool> SaveReviewAsync(Review review, CancellationToken ct);

    Task<bool> DeleteReviewAsync(Guid userId, string fragranceId, CancellationToken ct);

    Task<(IReadOnlyList<PublicReview> Items, int Total)> ListPublishedAsync(string fragranceId, int page, int pageSize, CancellationToken ct);

    Task<Review?> GetReviewByIdAsync(Guid id, CancellationToken ct);

    Task<IReadOnlyList<Guid>> GetReporterIdsAsync(string targetType, Guid targetId, CancellationToken ct);

    Task<(IReadOnlyList<ModerationItem> Items, int Total)> ListHiddenCollectionsAsync(int page, int pageSize, CancellationToken ct);

    /// <summary>False when the user already reported this item.</summary>
    Task<bool> AddReportAsync(Report report, CancellationToken ct);

    Task<(IReadOnlyList<ModerationItem> Items, int Total)> ListForModerationAsync(string view, int page, int pageSize, CancellationToken ct);

    /// <summary>Sets status and reason and clears the open reports of the review. False when it does not exist.</summary>
    Task<bool> SetReviewStatusAsync(Guid id, string status, string? reason, DateTimeOffset now, CancellationToken ct);

    Task<IReadOnlyList<Review>> GetUserReviewsAsync(Guid userId, CancellationToken ct);

    Task<IReadOnlyList<Report>> GetUserReportsAsync(Guid userId, CancellationToken ct);

    Task<int> CountCollectionsAsync(Guid userId, CancellationToken ct);

    Task<Collection?> GetCollectionAsync(Guid id, CancellationToken ct);

    Task<IReadOnlyList<(Collection Collection, int Items)>> ListCollectionsAsync(Guid userId, CancellationToken ct);

    Task<bool> SaveCollectionAsync(Collection collection, bool isNew, CancellationToken ct);

    Task<bool> DeleteCollectionAsync(Guid userId, Guid id, CancellationToken ct);

    Task<IReadOnlyList<CollectionItem>> GetItemsAsync(Guid collectionId, CancellationToken ct);

    /// <summary>False when the collection is full; adding an item twice is fine.</summary>
    Task<bool> AddItemAsync(Guid collectionId, string fragranceId, int maxItems, DateTimeOffset now, CancellationToken ct);

    Task<bool> RemoveItemAsync(Guid collectionId, string fragranceId, CancellationToken ct);

    Task<(IReadOnlyList<ModerationItem> Items, int Total)> ListReportedCollectionsAsync(int page, int pageSize, CancellationToken ct);

    /// <summary>Approved public collections of the owner (public, not held, not hidden), leaving out <paramref name="exceptId"/>.</summary>
    Task<int> CountApprovedPublicCollectionsAsync(Guid userId, Guid? exceptId, CancellationToken ct);

    Task<(IReadOnlyList<ModerationItem> Items, int Total)> ListHeldCollectionsAsync(int page, int pageSize, CancellationToken ct);

    /// <summary>Approve: the collection goes live. Reject: it goes back to private with the reason shown to the owner.</summary>
    Task<bool> ResolveHeldCollectionAsync(Guid id, bool approve, string? reason, DateTimeOffset now, CancellationToken ct);

    Task<bool> SetCollectionHiddenAsync(Guid id, bool hidden, string? reason, DateTimeOffset now, CancellationToken ct);

    Task<IReadOnlyList<(Collection Collection, string[] FragranceIds)>> GetUserCollectionsWithItemsAsync(Guid userId, CancellationToken ct);
}

/// <summary>A published review as the public sees it: nickname only, never a user id.</summary>
public sealed record PublicReview(Guid Id, string Nickname, int? Stars, string Text, string[] Chips, DateTimeOffset CreatedAt);

public sealed record ModerationItem(string Kind, Guid Id, string FragranceId, string Nickname, int? Stars, string Text, string Status, int ReportCount, DateTimeOffset CreatedAt);
