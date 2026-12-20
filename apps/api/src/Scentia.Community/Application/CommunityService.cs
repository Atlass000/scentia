using Microsoft.Extensions.Options;
using Scentia.Community.Domain;
using Scentia.Contracts;

namespace Scentia.Community.Application;

public enum RatingRejection { InvalidStars, UnknownFragrance, AccountTooNew }

public sealed record RatingResult(RatingRejection? Reason);

/// <summary>
/// Public numbers of one fragrance. <c>Score</c> is the trust-weighted score (null while confidence is "none"); counts below
/// <see cref="RankingKinds.MinPeople"/> are never shown (<c>Savers</c> null, <c>FewerThanFive</c> true).
/// </summary>
public sealed record CommunitySummary(string FragranceId, int RatingCount, double? Average, bool EnoughRatings,
    double? Score = null, string Confidence = ScoreRules.None, int? Savers = null, DateTimeOffset? ScoreUpdatedAt = null);

public sealed class CommunityService(ICommunityStore store, IFragranceLookup catalog, IAccountAge ages, IOptions<CommunityOptions> options, TimeProvider clock)
{
    public async Task<RatingResult> SetRatingAsync(Guid userId, string fragranceId, int stars, CancellationToken ct)
    {
        if (!CommunityRules.ValidStars(stars)) return new RatingResult(RatingRejection.InvalidStars);
        if (!await Exists(fragranceId, ct)) return new RatingResult(RatingRejection.UnknownFragrance);

        var now = clock.GetUtcNow();
        var created = await ages.GetCreatedAtAsync(userId, ct);
        var minimum = TimeSpan.FromHours(options.Value.MinAccountAgeHours);
        if (created is null || now - created.Value < minimum) return new RatingResult(RatingRejection.AccountTooNew);

        await store.SaveRatingAsync(userId, fragranceId, stars, now, ct);
        return new RatingResult(null);
    }

    public Task<bool> RemoveRatingAsync(Guid userId, string fragranceId, CancellationToken ct) => store.DeleteRatingAsync(userId, fragranceId, ct);

    public async Task<int?> GetMyRatingAsync(Guid userId, string fragranceId, CancellationToken ct) =>
        (await store.GetRatingAsync(userId, fragranceId, ct))?.Stars;

    /// <summary>Null when the fragrance is unknown or not published.</summary>
    public async Task<CommunitySummary?> GetSummaryAsync(string fragranceId, CancellationToken ct)
    {
        if (!await Exists(fragranceId, ct)) return null;
        var totals = await store.GetTotalsAsync(fragranceId, ct);
        var average = CommunityRules.Average(totals, options.Value.MinRatingsForAverage);
        var score = await store.GetScoreAsync(fragranceId, ct);
        return new CommunitySummary(fragranceId, totals.Count, average, average is not null,
            score?.Score is { } s ? Math.Round(s, 2) : null,
            score?.Confidence ?? ScoreRules.None,
            score is { Savers30d: >= RankingKinds.MinPeople } ? score.Savers30d : null,
            score?.UpdatedAt);
    }

    private async Task<bool> Exists(string fragranceId, CancellationToken ct) =>
        (await catalog.GetSummariesAsync([fragranceId], ct)).ContainsKey(fragranceId);
}

public sealed class CommunityUserData(ICommunityStore store) : IUserDataExporter, IUserDataEraser
{
    public string Name => "community";

    public async Task<object> ExportAsync(Guid userId, CancellationToken ct) => new
    {
        nickname = (await store.GetNicknameAsync(userId, ct))?.Value,
        ratings = (await store.GetUserRatingsAsync(userId, ct)).Select(r => new { r.FragranceId, r.Stars, r.CreatedAt, r.UpdatedAt }),
        reviews = (await store.GetUserReviewsAsync(userId, ct)).Select(r => new { r.FragranceId, r.Text, r.Chips, r.Status, r.Reason, r.CreatedAt, r.UpdatedAt }),
        collections = (await store.GetUserCollectionsWithItemsAsync(userId, ct)).Select(c => new { c.Collection.Name, c.Collection.Description, isPublic = c.Collection.IsPublic, held = c.Collection.Held, hidden = c.Collection.Hidden, c.Collection.CreatedAt, fragrances = c.FragranceIds }),
        reportsFiled = (await store.GetUserReportsAsync(userId, ct)).Select(r => new { r.TargetType, r.TargetId, r.Reason, r.Note, r.CreatedAt }),
    };

    public Task EraseAsync(Guid userId, CancellationToken ct) => store.EraseUserAsync(userId, ct);
}
