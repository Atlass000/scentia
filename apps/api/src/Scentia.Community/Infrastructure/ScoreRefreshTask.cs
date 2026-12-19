using Microsoft.Extensions.Logging;
using Microsoft.EntityFrameworkCore;
using Scentia.Community.Domain;
using Scentia.Contracts;

namespace Scentia.Community.Infrastructure;

/// <summary>
/// Nightly job (runs with the other retention tasks): recomputes <c>community.fragrance_scores</c> from ratings, favorites and
/// public collections. Idempotent; the table is replaced in one transaction, so a failed run leaves the old scores in place.
/// User ids are used in memory to count distinct people and are never written.
/// </summary>
public sealed class ScoreRefreshTask(CommunityDb db, IAccountAges ages, IFavoriteStats favorites, ILogger<ScoreRefreshTask> log) : IRetentionTask
{
    public const int SaverWindowDays = 30;
    public const int TrendRecentDays = 7;
    public const int TrendBaselineDays = 28;

    public string Name => "community-scores";

    public async Task<int> RunAsync(DateTimeOffset now, CancellationToken cancellationToken)
    {
        var ratings = await db.Ratings.AsNoTracking().Select(r => new { r.UserId, r.FragranceId, r.Stars, r.CreatedAt }).ToListAsync(cancellationToken);
        var created = await ages.GetCreatedAtAsync(ratings.Select(r => r.UserId).Distinct().ToList(), cancellationToken);
        RatingInput Input(int stars, DateTimeOffset at, Guid user) =>
            new(stars, at, created.TryGetValue(user, out var c) ? c : null);

        var inputs = ratings.Select(r => (r.FragranceId, Input: Input(r.Stars, r.CreatedAt, r.UserId))).ToList();
        var mean = ScoreRules.SiteMean(inputs.Select(i => i.Input));
        var byFragrance = inputs.GroupBy(i => i.FragranceId).ToDictionary(g => g.Key, g => g.Select(i => i.Input).ToList());

        var since = now.AddDays(-(TrendRecentDays + TrendBaselineDays));
        var saves = (await favorites.GetSavesSinceAsync(since, cancellationToken)).ToList();
        var shared = await (from i in db.CollectionItems.AsNoTracking()
                            join c in db.Collections.AsNoTracking() on i.CollectionId equals c.Id
                            where c.IsPublic && !c.Hidden && i.AddedAt >= since
                            select new SaveEvent(c.UserId, i.FragranceId, i.AddedAt)).ToListAsync(cancellationToken);
        saves.AddRange(shared);

        var rows = new Dictionary<string, FragranceScore>();
        FragranceScore Row(string id) => rows.TryGetValue(id, out var r) ? r : rows[id] = new FragranceScore { FragranceId = id, UpdatedAt = now };

        foreach (var (id, list) in byFragrance)
        {
            var result = ScoreRules.Compute(list, mean);
            var row = Row(id);
            (row.Raters, row.RatersWeighted, row.Score, row.Confidence) = (result.Raters, result.RatersWeighted, result.Score, result.Confidence);
        }

        // Momentum counts people, not events: one member adding a fragrance to 50 collections is one event.
        var events = saves.Select(x => (x.FragranceId, x.UserId, At: x.SavedAt))
            .Concat(ratings.Where(r => r.CreatedAt >= since).Select(r => (r.FragranceId, r.UserId, At: r.CreatedAt)));
        foreach (var group in events.GroupBy(e => e.FragranceId))
        {
            var row = Row(group.Key);
            row.Events7d = group.Where(e => e.At >= now.AddDays(-TrendRecentDays)).Select(e => e.UserId).Distinct().Count();
            row.EventsPrev28d = group.Where(e => e.At < now.AddDays(-TrendRecentDays)).Select(e => e.UserId).Distinct().Count();
        }

        foreach (var group in saves.GroupBy(s => s.FragranceId))
        {
            Row(group.Key).Savers30d = group.Where(s => s.SavedAt >= now.AddDays(-SaverWindowDays)).Select(s => s.UserId).Distinct().Count();
        }

        await using var tx = await db.Database.BeginTransactionAsync(cancellationToken);
        await db.Scores.ExecuteDeleteAsync(cancellationToken);
        db.ChangeTracker.Clear();
        db.Scores.AddRange(rows.Values);
        await db.SaveChangesAsync(cancellationToken);
        await tx.CommitAsync(cancellationToken);
        log.LogInformation("Scores refreshed: {Fragrances} fragrances, {Ratings} ratings, {Saves} save events", rows.Count, ratings.Count, saves.Count);
        return 0; // nothing is expired or erased here; the log line carries the counts
    }
}
