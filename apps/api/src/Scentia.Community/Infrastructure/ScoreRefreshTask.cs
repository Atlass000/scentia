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

    /// <summary>How many fragrances' ratings are read at a time; memory stays bounded by this, not by the number of ratings.</summary>
    public int BatchSize { get; set; } = 500;

    private async Task<List<string>> NextFragranceIdsAsync(string? after, CancellationToken ct) =>
        await db.Ratings.AsNoTracking()
            .Where(r => after == null || string.Compare(r.FragranceId, after) > 0)
            .Select(r => r.FragranceId).Distinct().OrderBy(id => id).Take(Math.Max(1, BatchSize)).ToListAsync(ct);

    private async Task<List<(string FragranceId, Guid UserId, RatingInput Input)>> LoadBatchAsync(List<string> ids, CancellationToken ct)
    {
        var ratings = await db.Ratings.AsNoTracking().Where(r => ids.Contains(r.FragranceId))
            .Select(r => new { r.UserId, r.FragranceId, r.Stars, r.CreatedAt }).ToListAsync(ct);
        var created = await ages.GetCreatedAtAsync(ratings.Select(r => r.UserId).Distinct().ToList(), ct);
        return ratings.Select(r => (r.FragranceId, r.UserId, new RatingInput(r.Stars, r.CreatedAt, created.TryGetValue(r.UserId, out var c) ? c : null))).ToList();
    }

    public async Task<int> RunAsync(DateTimeOffset now, CancellationToken cancellationToken)
    {
        // Pass 1: the site mean, accumulated batch by batch (it only needs a weighted sum and a total weight).
        double meanSum = 0, meanWeight = 0;
        var ratingCount = 0;
        for (string? after = null; ;)
        {
            var ids = await NextFragranceIdsAsync(after, cancellationToken);
            if (ids.Count == 0) break;
            after = ids[^1];
            foreach (var (_, _, input) in await LoadBatchAsync(ids, cancellationToken))
            {
                var w = ScoreRules.AgeWeight(input);
                meanSum += w * Math.Clamp(input.Stars, 1, 5);
                meanWeight += w;
                ratingCount++;
            }
        }

        var mean = meanWeight > 0 ? meanSum / meanWeight : ScoreRules.DefaultMean;

        var since = now.AddDays(-(TrendRecentDays + TrendBaselineDays));
        var saves = (await favorites.GetSavesSinceAsync(since, cancellationToken)).ToList();
        var shared = await (from i in db.CollectionItems.AsNoTracking()
                            join c in db.Collections.AsNoTracking() on i.CollectionId equals c.Id
                            where c.IsPublic && !c.Held && !c.Hidden && i.AddedAt >= since
                            select new SaveEvent(c.UserId, i.FragranceId, i.AddedAt)).ToListAsync(cancellationToken);
        saves.AddRange(shared);
        // Saves are windowed to the last 35 days, so they stay in memory; ratings, the big table, do not.
        var savesByFragrance = saves.GroupBy(s => s.FragranceId).ToDictionary(g => g.Key, g => g.ToList());

        var rows = new Dictionary<string, FragranceScore>();
        FragranceScore Row(string id) => rows.TryGetValue(id, out var r) ? r : rows[id] = new FragranceScore { FragranceId = id, UpdatedAt = now };

        void Momentum(string fragranceId, IEnumerable<(Guid UserId, DateTimeOffset At)> ratingEvents)
        {
            // Momentum counts people, not events: one member adding a fragrance to 50 collections is one event.
            var events = (savesByFragrance.TryGetValue(fragranceId, out var list) ? list.Select(x => (x.UserId, At: x.SavedAt)) : []).Concat(ratingEvents).ToList();
            if (events.Count == 0) return;
            var row = Row(fragranceId);
            row.Events7d = events.Where(e => e.At >= now.AddDays(-TrendRecentDays)).Select(e => e.UserId).Distinct().Count();
            row.EventsPrev28d = events.Where(e => e.At < now.AddDays(-TrendRecentDays)).Select(e => e.UserId).Distinct().Count();
        }

        // Pass 2: scores and momentum, one batch of fragrances at a time.
        var seen = new HashSet<string>();
        for (string? after = null; ;)
        {
            var ids = await NextFragranceIdsAsync(after, cancellationToken);
            if (ids.Count == 0) break;
            after = ids[^1];
            var batch = await LoadBatchAsync(ids, cancellationToken);
            foreach (var group in batch.GroupBy(b => b.FragranceId))
            {
                seen.Add(group.Key);
                var result = ScoreRules.Compute(group.Select(g => g.Input).ToList(), mean);
                var row = Row(group.Key);
                (row.Raters, row.RatersWeighted, row.Score, row.Confidence) = (result.Raters, result.RatersWeighted, result.Score, result.Confidence);
                Momentum(group.Key, group.Where(g => g.Input.RatedAt >= since).Select(g => (g.UserId, g.Input.RatedAt)));
            }
        }

        // Fragrances that were only saved, never rated.
        foreach (var id in savesByFragrance.Keys.Where(k => !seen.Contains(k)).ToList())
        {
            Momentum(id, []);
        }

        foreach (var (id, list) in savesByFragrance)
        {
            Row(id).Savers30d = list.Where(s => s.SavedAt >= now.AddDays(-SaverWindowDays)).Select(s => s.UserId).Distinct().Count();
        }

        await using var tx = await db.Database.BeginTransactionAsync(cancellationToken);
        await db.Scores.ExecuteDeleteAsync(cancellationToken);
        db.ChangeTracker.Clear();
        db.Scores.AddRange(rows.Values);
        await db.SaveChangesAsync(cancellationToken);
        await tx.CommitAsync(cancellationToken);
        log.LogInformation("Scores refreshed: {Fragrances} fragrances, {Ratings} ratings, {Saves} save events", rows.Count, ratingCount, saves.Count);
        return 0; // nothing is expired or erased here; the log line carries the counts
    }
}
