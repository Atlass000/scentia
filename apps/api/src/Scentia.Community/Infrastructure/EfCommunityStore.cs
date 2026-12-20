using Microsoft.EntityFrameworkCore;
using Npgsql;
using Scentia.Community.Application;
using Scentia.Community.Domain;

namespace Scentia.Community.Infrastructure;

public sealed class EfCommunityStore(CommunityDb db) : ICommunityStore
{
    public Task<Rating?> GetRatingAsync(Guid userId, string fragranceId, CancellationToken ct) =>
        db.Ratings.AsNoTracking().FirstOrDefaultAsync(r => r.UserId == userId && r.FragranceId == fragranceId, ct);

    public async Task SaveRatingAsync(Guid userId, string fragranceId, int stars, DateTimeOffset now, CancellationToken ct)
    {
        // One statement, so two parallel requests of the same user cannot collide on the key.
        await db.Database.ExecuteSqlInterpolatedAsync($@"
            insert into community.ratings (""UserId"", ""FragranceId"", ""Stars"", ""CreatedAt"", ""UpdatedAt"")
            values ({userId}, {fragranceId}, {stars}, {now}, {now})
            on conflict (""UserId"", ""FragranceId"") do update set ""Stars"" = excluded.""Stars"", ""UpdatedAt"" = excluded.""UpdatedAt""", ct);
    }

    public async Task<bool> DeleteRatingAsync(Guid userId, string fragranceId, CancellationToken ct) =>
        await db.Ratings.Where(r => r.UserId == userId && r.FragranceId == fragranceId).ExecuteDeleteAsync(ct) > 0;

    public async Task<RatingTotals> GetTotalsAsync(string fragranceId, CancellationToken ct)
    {
        var row = await db.Ratings.AsNoTracking().Where(r => r.FragranceId == fragranceId)
            .GroupBy(_ => 1).Select(g => new { Count = g.Count(), Sum = g.Sum(r => r.Stars) }).FirstOrDefaultAsync(ct);
        return row is null ? new RatingTotals(0, 0) : new RatingTotals(row.Count, row.Sum);
    }

    public Task<FragranceScore?> GetScoreAsync(string fragranceId, CancellationToken ct) =>
        db.Scores.AsNoTracking().FirstOrDefaultAsync(s => s.FragranceId == fragranceId, ct);

    public async Task<IReadOnlyList<FragranceScore>> ListScoresAsync(string kind, int take, CancellationToken ct)
    {
        var scores = db.Scores.AsNoTracking();
        switch (kind)
        {
            case RankingKinds.Top:
                return await scores.Where(s => s.Score != null && s.RatersWeighted >= RankingKinds.MinEntries)
                    .OrderByDescending(s => s.Score).ThenByDescending(s => s.RatersWeighted).ThenBy(s => s.FragranceId).Take(take).ToListAsync(ct);
            case RankingKinds.Saved:
                return await scores.Where(s => s.Savers30d >= RankingKinds.MinEntries)
                    .OrderByDescending(s => s.Savers30d).ThenBy(s => s.FragranceId).Take(take).ToListAsync(ct);
            default:
                // Rising: the last 7 days run faster than the 28 days before (per day), with enough events to mean something.
                return await scores.Where(s => s.Events7d + s.EventsPrev28d >= RankingKinds.MinEntries && s.Events7d * 4.0 > s.EventsPrev28d * 1.25)
                    .OrderByDescending(s => s.Events7d * 4.0 / (s.EventsPrev28d < 4 ? 4 : s.EventsPrev28d)).ThenByDescending(s => s.Events7d).ThenBy(s => s.FragranceId)
                    .Take(take).ToListAsync(ct);
        }
    }

    public async Task<IReadOnlyList<Rating>> GetUserRatingsAsync(Guid userId, CancellationToken ct) =>
        await db.Ratings.AsNoTracking().Where(r => r.UserId == userId).OrderBy(r => r.CreatedAt).ToListAsync(ct);

    public async Task EraseUserAsync(Guid userId, CancellationToken ct)
    {
        await db.Ratings.Where(r => r.UserId == userId).ExecuteDeleteAsync(ct);
        // Reports about the user's reviews go with the reviews; reports the user filed are deleted too.
        var reviewIds = db.Reviews.Where(r => r.UserId == userId).Select(r => r.Id);
        await db.Reports.Where(r => r.ReporterId == userId || (r.TargetType == "review" && reviewIds.Contains(r.TargetId))).ExecuteDeleteAsync(ct);
        await db.Reviews.Where(r => r.UserId == userId).ExecuteDeleteAsync(ct);
        var collectionIds = db.Collections.Where(c => c.UserId == userId).Select(c => c.Id);
        await db.Reports.Where(r => r.TargetType == "collection" && collectionIds.Contains(r.TargetId)).ExecuteDeleteAsync(ct);
        await db.CollectionItems.Where(i => collectionIds.Contains(i.CollectionId)).ExecuteDeleteAsync(ct);
        await db.Collections.Where(c => c.UserId == userId).ExecuteDeleteAsync(ct);
        await db.Nicknames.Where(n => n.UserId == userId).ExecuteDeleteAsync(ct);
    }

    public Task<Nickname?> GetNicknameAsync(Guid userId, CancellationToken ct) =>
        db.Nicknames.AsNoTracking().FirstOrDefaultAsync(n => n.UserId == userId, ct);

    public async Task<bool> SaveNicknameAsync(Guid userId, string value, DateTimeOffset changedAt, CancellationToken ct)
    {
        var normalized = NicknameRules.Skeleton(value);
        try
        {
            var affected = await db.Database.ExecuteSqlInterpolatedAsync($@"
                insert into community.nicknames (""UserId"", ""Value"", ""Normalized"", ""ChangedAt"")
                values ({userId}, {value}, {normalized}, {changedAt})
                on conflict (""UserId"") do update set ""Value"" = excluded.""Value"", ""Normalized"" = excluded.""Normalized"", ""ChangedAt"" = excluded.""ChangedAt""", ct);
            return affected > 0;
        }
        catch (DbUpdateException e) when (e.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            return false;
        }
        catch (PostgresException e) when (e.SqlState == PostgresErrorCodes.UniqueViolation)
        {
            return false;
        }
    }

    public Task<Review?> GetReviewAsync(Guid userId, string fragranceId, CancellationToken ct) =>
        db.Reviews.AsNoTracking().FirstOrDefaultAsync(r => r.UserId == userId && r.FragranceId == fragranceId, ct);

    public Task<int> CountPublishedReviewsAsync(Guid userId, CancellationToken ct) =>
        db.Reviews.CountAsync(r => r.UserId == userId && r.Status == ReviewStatus.Published, ct);

    public Task<int> CountReviewsCreatedSinceAsync(Guid userId, DateTimeOffset since, CancellationToken ct) =>
        db.Reviews.CountAsync(r => r.UserId == userId && r.CreatedAt >= since, ct);

    public async Task<bool> SaveReviewAsync(Review review, CancellationToken ct)
    {
        try
        {
            if (await db.Reviews.AnyAsync(r => r.Id == review.Id, ct)) db.Reviews.Update(review);
            else db.Reviews.Add(review);
            await db.SaveChangesAsync(ct);
            return true;
        }
        catch (DbUpdateException e) when (e.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            db.ChangeTracker.Clear();
            return false;
        }
    }

    public async Task<bool> DeleteReviewAsync(Guid userId, string fragranceId, CancellationToken ct)
    {
        var id = await db.Reviews.Where(r => r.UserId == userId && r.FragranceId == fragranceId).Select(r => (Guid?)r.Id).FirstOrDefaultAsync(ct);
        if (id is null) return false;
        await db.Reports.Where(r => r.TargetType == "review" && r.TargetId == id).ExecuteDeleteAsync(ct);
        return await db.Reviews.Where(r => r.Id == id).ExecuteDeleteAsync(ct) > 0;
    }

    public async Task<(IReadOnlyList<PublicReview> Items, int Total)> ListPublishedAsync(string fragranceId, int page, int pageSize, CancellationToken ct)
    {
        var query = db.Reviews.AsNoTracking().Where(r => r.FragranceId == fragranceId && r.Status == ReviewStatus.Published);
        var total = await query.CountAsync(ct);
        var rows = await query
            .OrderByDescending(r => r.CreatedAt).Skip((page - 1) * pageSize).Take(pageSize)
            .Select(r => new
            {
                r.Id, r.Text, r.Chips, r.CreatedAt,
                Nickname = db.Nicknames.Where(n => n.UserId == r.UserId).Select(n => n.Value).FirstOrDefault(),
                Stars = db.Ratings.Where(x => x.UserId == r.UserId && x.FragranceId == r.FragranceId).Select(x => (int?)x.Stars).FirstOrDefault(),
            }).ToListAsync(ct);
        return (rows.Select(r => new PublicReview(r.Id, r.Nickname ?? "", r.Stars, r.Text, r.Chips, r.CreatedAt)).ToList(), total);
    }

    public Task<Review?> GetReviewByIdAsync(Guid id, CancellationToken ct) =>
        db.Reviews.AsNoTracking().FirstOrDefaultAsync(r => r.Id == id, ct);

    public async Task<bool> AddReportAsync(Report report, CancellationToken ct)
    {
        try
        {
            db.Reports.Add(report);
            await db.SaveChangesAsync(ct);
            return true;
        }
        catch (DbUpdateException e) when (e.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            db.ChangeTracker.Clear();
            return false;
        }
    }

    public async Task<(IReadOnlyList<ModerationItem> Items, int Total)> ListForModerationAsync(string view, int page, int pageSize, CancellationToken ct)
    {
        var query = view == "hidden"
            ? db.Reviews.AsNoTracking().Where(r => r.Status == ReviewStatus.Hidden)
            : view == "reported"
            ? db.Reviews.AsNoTracking().Where(r => r.Status == ReviewStatus.Published && db.Reports.Any(x => x.TargetType == "review" && x.TargetId == r.Id))
            : db.Reviews.AsNoTracking().Where(r => r.Status == ReviewStatus.Pending);
        var total = await query.CountAsync(ct);
        var rows = await query.OrderBy(r => r.UpdatedAt).Skip((page - 1) * pageSize).Take(pageSize)
            .Select(r => new
            {
                r.Id, r.FragranceId, r.Text, r.Status, r.CreatedAt,
                Nickname = db.Nicknames.Where(n => n.UserId == r.UserId).Select(n => n.Value).FirstOrDefault(),
                Stars = db.Ratings.Where(x => x.UserId == r.UserId && x.FragranceId == r.FragranceId).Select(x => (int?)x.Stars).FirstOrDefault(),
                Reports = db.Reports.Count(x => x.TargetType == "review" && x.TargetId == r.Id),
            }).ToListAsync(ct);
        return (rows.Select(r => new ModerationItem("review", r.Id, r.FragranceId, r.Nickname ?? "", r.Stars, r.Text, r.Status, r.Reports, r.CreatedAt)).ToList(), total);
    }

    public async Task<IReadOnlyList<Guid>> GetReporterIdsAsync(string targetType, Guid targetId, CancellationToken ct) =>
        await db.Reports.AsNoTracking().Where(r => r.TargetType == targetType && r.TargetId == targetId).Select(r => r.ReporterId).Distinct().ToListAsync(ct);

    public async Task<(IReadOnlyList<ModerationItem> Items, int Total)> ListHiddenCollectionsAsync(int page, int pageSize, CancellationToken ct)
    {
        var query = db.Collections.AsNoTracking().Where(c => c.Hidden);
        var total = await query.CountAsync(ct);
        var rows = await query.OrderByDescending(c => c.UpdatedAt).Skip((page - 1) * pageSize).Take(pageSize)
            .Select(c => new
            {
                c.Id, c.Name, c.Description, c.CreatedAt,
                Nickname = db.Nicknames.Where(n => n.UserId == c.UserId).Select(n => n.Value).FirstOrDefault(),
            }).ToListAsync(ct);
        return (rows.Select(c => new ModerationItem("collection", c.Id, "", c.Nickname ?? "", null, c.Name + (c.Description.Length > 0 ? " - " + c.Description : ""), "hidden", 0, c.CreatedAt)).ToList(), total);
    }

    public async Task<bool> SetReviewStatusAsync(Guid id, string status, string? reason, DateTimeOffset now, CancellationToken ct)
    {
        var changed = await db.Reviews.Where(r => r.Id == id)
            .ExecuteUpdateAsync(s => s.SetProperty(r => r.Status, status).SetProperty(r => r.Reason, reason).SetProperty(r => r.UpdatedAt, now), ct);
        if (changed == 0) return false;
        await db.Reports.Where(r => r.TargetType == "review" && r.TargetId == id).ExecuteDeleteAsync(ct);
        return true;
    }

    public async Task<IReadOnlyList<Review>> GetUserReviewsAsync(Guid userId, CancellationToken ct) =>
        await db.Reviews.AsNoTracking().Where(r => r.UserId == userId).OrderBy(r => r.CreatedAt).ToListAsync(ct);

    public async Task<IReadOnlyList<Report>> GetUserReportsAsync(Guid userId, CancellationToken ct) =>
        await db.Reports.AsNoTracking().Where(r => r.ReporterId == userId).OrderBy(r => r.CreatedAt).ToListAsync(ct);

    public Task<int> CountCollectionsAsync(Guid userId, CancellationToken ct) => db.Collections.CountAsync(c => c.UserId == userId, ct);

    public Task<Collection?> GetCollectionAsync(Guid id, CancellationToken ct) => db.Collections.AsNoTracking().FirstOrDefaultAsync(c => c.Id == id, ct);

    public async Task<IReadOnlyList<(Collection Collection, int Items)>> ListCollectionsAsync(Guid userId, CancellationToken ct)
    {
        var rows = await db.Collections.AsNoTracking().Where(c => c.UserId == userId).OrderBy(c => c.CreatedAt)
            .Select(c => new { Collection = c, Items = db.CollectionItems.Count(i => i.CollectionId == c.Id) }).ToListAsync(ct);
        return rows.Select(r => (r.Collection, r.Items)).ToList();
    }

    public async Task<bool> SaveCollectionAsync(Collection collection, bool isNew, CancellationToken ct)
    {
        if (isNew) db.Collections.Add(collection);
        else db.Collections.Update(collection);
        await db.SaveChangesAsync(ct);
        db.ChangeTracker.Clear();
        return true;
    }

    public async Task<bool> DeleteCollectionAsync(Guid userId, Guid id, CancellationToken ct)
    {
        if (!await db.Collections.AnyAsync(c => c.Id == id && c.UserId == userId, ct)) return false;
        await db.Reports.Where(r => r.TargetType == "collection" && r.TargetId == id).ExecuteDeleteAsync(ct);
        await db.CollectionItems.Where(i => i.CollectionId == id).ExecuteDeleteAsync(ct);
        return await db.Collections.Where(c => c.Id == id && c.UserId == userId).ExecuteDeleteAsync(ct) > 0;
    }

    public async Task<IReadOnlyList<CollectionItem>> GetItemsAsync(Guid collectionId, CancellationToken ct) =>
        await db.CollectionItems.AsNoTracking().Where(i => i.CollectionId == collectionId).OrderBy(i => i.AddedAt).ToListAsync(ct);

    public async Task<bool> AddItemAsync(Guid collectionId, string fragranceId, int maxItems, DateTimeOffset now, CancellationToken ct)
    {
        // A lock per collection, so parallel adds cannot push it past the limit.
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.Database.ExecuteSqlInterpolatedAsync($"select pg_advisory_xact_lock(hashtextextended({collectionId.ToString()}, 0))", ct);
        if (await db.CollectionItems.AnyAsync(i => i.CollectionId == collectionId && i.FragranceId == fragranceId, ct))
        {
            await tx.CommitAsync(ct);
            return true;
        }

        if (await db.CollectionItems.CountAsync(i => i.CollectionId == collectionId, ct) >= maxItems) return false;
        db.CollectionItems.Add(new CollectionItem { CollectionId = collectionId, FragranceId = fragranceId, AddedAt = now });
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        db.ChangeTracker.Clear();
        return true;
    }

    public async Task<bool> RemoveItemAsync(Guid collectionId, string fragranceId, CancellationToken ct) =>
        await db.CollectionItems.Where(i => i.CollectionId == collectionId && i.FragranceId == fragranceId).ExecuteDeleteAsync(ct) > 0;

    public async Task<(IReadOnlyList<ModerationItem> Items, int Total)> ListReportedCollectionsAsync(int page, int pageSize, CancellationToken ct)
    {
        var query = db.Collections.AsNoTracking().Where(c => c.IsPublic && !c.Hidden && db.Reports.Any(x => x.TargetType == "collection" && x.TargetId == c.Id));
        var total = await query.CountAsync(ct);
        var rows = await query.OrderBy(c => c.UpdatedAt).Skip((page - 1) * pageSize).Take(pageSize)
            .Select(c => new
            {
                c.Id, c.Name, c.Description, c.CreatedAt,
                Nickname = db.Nicknames.Where(n => n.UserId == c.UserId).Select(n => n.Value).FirstOrDefault(),
                Reports = db.Reports.Count(x => x.TargetType == "collection" && x.TargetId == c.Id),
            }).ToListAsync(ct);
        return (rows.Select(c => new ModerationItem("collection", c.Id, "", c.Nickname ?? "", null, c.Name + (c.Description.Length > 0 ? " - " + c.Description : ""), "published", c.Reports, c.CreatedAt)).ToList(), total);
    }

    public Task<int> CountApprovedPublicCollectionsAsync(Guid userId, Guid? exceptId, CancellationToken ct) =>
        db.Collections.CountAsync(c => c.UserId == userId && c.IsPublic && !c.Held && !c.Hidden && (exceptId == null || c.Id != exceptId), ct);

    public async Task<(IReadOnlyList<ModerationItem> Items, int Total)> ListHeldCollectionsAsync(int page, int pageSize, CancellationToken ct)
    {
        var query = db.Collections.AsNoTracking().Where(c => c.Held && c.IsPublic && !c.Hidden);
        var total = await query.CountAsync(ct);
        var rows = await query.OrderBy(c => c.UpdatedAt).Skip((page - 1) * pageSize).Take(pageSize)
            .Select(c => new
            {
                c.Id, c.Name, c.Description, c.CreatedAt,
                Nickname = db.Nicknames.Where(n => n.UserId == c.UserId).Select(n => n.Value).FirstOrDefault(),
            }).ToListAsync(ct);
        return (rows.Select(c => new ModerationItem("collection", c.Id, "", c.Nickname ?? "", null, c.Name + (c.Description.Length > 0 ? " - " + c.Description : ""), "pending", 0, c.CreatedAt)).ToList(), total);
    }

    public async Task<bool> ResolveHeldCollectionAsync(Guid id, bool approve, string? reason, DateTimeOffset now, CancellationToken ct)
    {
        var changed = approve
            ? await db.Collections.Where(c => c.Id == id && c.Held).ExecuteUpdateAsync(s => s.SetProperty(c => c.Held, false).SetProperty(c => c.Reason, (string?)null).SetProperty(c => c.UpdatedAt, now), ct)
            : await db.Collections.Where(c => c.Id == id && c.Held).ExecuteUpdateAsync(s => s.SetProperty(c => c.Held, false).SetProperty(c => c.IsPublic, false).SetProperty(c => c.Reason, reason).SetProperty(c => c.UpdatedAt, now), ct);
        return changed > 0;
    }

    public async Task<bool> SetCollectionHiddenAsync(Guid id, bool hidden, string? reason, DateTimeOffset now, CancellationToken ct)
    {
        var changed = await db.Collections.Where(c => c.Id == id)
            .ExecuteUpdateAsync(s => s.SetProperty(c => c.Hidden, hidden).SetProperty(c => c.Reason, reason).SetProperty(c => c.UpdatedAt, now), ct);
        if (changed == 0) return false;
        await db.Reports.Where(r => r.TargetType == "collection" && r.TargetId == id).ExecuteDeleteAsync(ct);
        return true;
    }

    public async Task<IReadOnlyList<(Collection Collection, string[] FragranceIds)>> GetUserCollectionsWithItemsAsync(Guid userId, CancellationToken ct)
    {
        var collections = await db.Collections.AsNoTracking().Where(c => c.UserId == userId).OrderBy(c => c.CreatedAt).ToListAsync(ct);
        var ids = collections.Select(c => c.Id).ToList();
        var items = await db.CollectionItems.AsNoTracking().Where(i => ids.Contains(i.CollectionId)).OrderBy(i => i.AddedAt).ToListAsync(ct);
        return collections.Select(c => (c, items.Where(i => i.CollectionId == c.Id).Select(i => i.FragranceId).ToArray())).ToList();
    }
}

public sealed class CommunityHealth(CommunityDb db) : Scentia.Contracts.IModuleHealth
{
    public async Task<Scentia.Contracts.ModuleHealth> CheckAsync(CancellationToken ct) => await ModuleHealthCheck.RunAsync("community", db, ct);
}
