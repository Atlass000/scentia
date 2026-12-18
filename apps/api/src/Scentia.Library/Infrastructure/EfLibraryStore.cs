using Microsoft.EntityFrameworkCore;
using Scentia.Library.Application;
using Scentia.Library.Domain;

namespace Scentia.Library.Infrastructure;

public sealed class EfLibraryStore(LibraryDb db) : ILibraryStore
{
    // One writer per user (or per key) at a time: this is what makes limits impossible to race past.
    private Task LockAsync(string key, CancellationToken ct) =>
        db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({key}, 0))", ct);

    public async Task<IReadOnlyList<Favorite>> ListFavoritesAsync(Guid userId, int max, CancellationToken ct) =>
        await db.Favorites.AsNoTracking().Where(f => f.UserId == userId).OrderByDescending(f => f.SavedAt).Take(max).ToListAsync(ct);

    public Task<int> CountFavoritesAsync(Guid userId, CancellationToken ct) =>
        db.Favorites.CountAsync(f => f.UserId == userId, ct);

    public async Task<AddFavoriteResult> AddFavoriteAsync(Guid userId, string fragranceId, int limit, DateTimeOffset now, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await LockAsync($"u:{userId}", ct);
        if (await db.Favorites.AnyAsync(f => f.UserId == userId && f.FragranceId == fragranceId, ct))
        {
            return AddFavoriteResult.AlreadySaved;
        }

        if (await db.Favorites.CountAsync(f => f.UserId == userId, ct) >= limit)
        {
            return AddFavoriteResult.LimitReached;
        }

        db.Favorites.Add(new Favorite { UserId = userId, FragranceId = fragranceId, SavedAt = now });
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return AddFavoriteResult.Added;
    }

    public async Task<bool> RemoveFavoriteAsync(Guid userId, string fragranceId, CancellationToken ct) =>
        await db.Favorites.Where(f => f.UserId == userId && f.FragranceId == fragranceId).ExecuteDeleteAsync(ct) > 0;

    public async Task AddHistoryAsync(SearchHistoryEntry entry, int keep, DateTimeOffset keepNewerThan, CancellationToken ct)
    {
        db.SearchHistory.Add(entry);
        await db.SaveChangesAsync(ct);
        var userId = entry.UserId;
        // Retention: only the newest `keep` entries, and nothing older than the retention period.
        var newest = db.SearchHistory.Where(h => h.UserId == userId).OrderByDescending(h => h.CreatedAt).Take(keep).Select(h => h.Id);
        await db.SearchHistory.Where(h => h.UserId == userId && (!newest.Contains(h.Id) || h.CreatedAt < keepNewerThan)).ExecuteDeleteAsync(ct);
    }

    public async Task<IReadOnlyList<SearchHistoryEntry>> ListHistoryAsync(Guid userId, CancellationToken ct) =>
        await db.SearchHistory.AsNoTracking().Where(h => h.UserId == userId).OrderByDescending(h => h.CreatedAt).Take(100).ToListAsync(ct);

    public async Task<bool> DeleteHistoryAsync(Guid userId, Guid id, CancellationToken ct) =>
        await db.SearchHistory.Where(h => h.UserId == userId && h.Id == id).ExecuteDeleteAsync(ct) > 0;

    public Task ClearHistoryAsync(Guid userId, CancellationToken ct) =>
        db.SearchHistory.Where(h => h.UserId == userId).ExecuteDeleteAsync(ct);

    public async Task<ConsumeResult> TryConsumeAsync(Guid userId, DateOnly today, int dailyLimit, int monthlyLimit, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await LockAsync($"u:{userId}", ct);
        var monthStart = new DateOnly(today.Year, today.Month, 1);
        var monthEnd = monthStart.AddMonths(1);
        var days = await db.UsageCounters.Where(c => c.UserId == userId && c.Day >= monthStart && c.Day < monthEnd).ToListAsync(ct);
        var row = days.FirstOrDefault(c => c.Day == today);
        var usedToday = row?.Count ?? 0;
        var usedMonth = days.Sum(c => c.Count);
        if (usedToday >= dailyLimit) return new ConsumeResult(false, "daily", usedToday, usedMonth);
        if (usedMonth >= monthlyLimit) return new ConsumeResult(false, "monthly", usedToday, usedMonth);

        if (row is null) db.UsageCounters.Add(new UsageCounter { UserId = userId, Day = today, Count = 1 });
        else row.Count++;
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return new ConsumeResult(true, null, usedToday + 1, usedMonth + 1);
    }

    public Task RefundAsync(Guid userId, DateOnly day, CancellationToken ct) =>
        db.UsageCounters.Where(c => c.UserId == userId && c.Day == day && c.Count > 0)
            .ExecuteUpdateAsync(s => s.SetProperty(c => c.Count, c => c.Count - 1), ct);

    public async Task<UsageSnapshot> GetUsageAsync(Guid userId, DateOnly today, CancellationToken ct)
    {
        var monthStart = new DateOnly(today.Year, today.Month, 1);
        var days = await db.UsageCounters.AsNoTracking()
            .Where(c => c.UserId == userId && c.Day >= monthStart && c.Day < monthStart.AddMonths(1)).ToListAsync(ct);
        return new UsageSnapshot(days.FirstOrDefault(c => c.Day == today)?.Count ?? 0, days.Sum(c => c.Count));
    }

    public async Task<ConsumeResult> TryConsumeAnonymousAsync(string key, DateOnly today, int dailyLimit, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await LockAsync($"a:{key}", ct);
        var yesterday = today.AddDays(-1);
        await db.AnonymousUsage.Where(a => a.Day < yesterday).ExecuteDeleteAsync(ct); // kept two days only
        var row = await db.AnonymousUsage.FirstOrDefaultAsync(a => a.Key == key && a.Day == today, ct);
        var used = row?.Count ?? 0;
        if (used >= dailyLimit) return new ConsumeResult(false, "daily", used, used);

        if (row is null) db.AnonymousUsage.Add(new AnonymousUsage { Key = key, Day = today, Count = 1 });
        else row.Count++;
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return new ConsumeResult(true, null, used + 1, used + 1);
    }

    public Task RefundAnonymousAsync(string key, DateOnly day, CancellationToken ct) =>
        db.AnonymousUsage.Where(a => a.Key == key && a.Day == day && a.Count > 0)
            .ExecuteUpdateAsync(s => s.SetProperty(a => a.Count, a => a.Count - 1), ct);

    public async Task<IReadOnlyList<UsageCounter>> ListUsageAsync(Guid userId, CancellationToken ct) =>
        await db.UsageCounters.AsNoTracking().Where(c => c.UserId == userId).OrderBy(c => c.Day).ToListAsync(ct);

    public Task<TasteProfile?> GetTasteAsync(Guid userId, CancellationToken ct) =>
        db.TasteProfiles.AsNoTracking().SingleOrDefaultAsync(t => t.UserId == userId, ct);

    public async Task SaveTasteAsync(TasteProfile profile, CancellationToken ct)
    {
        var existing = await db.TasteProfiles.SingleOrDefaultAsync(t => t.UserId == profile.UserId, ct);
        if (existing is null)
        {
            db.TasteProfiles.Add(profile);
        }
        else
        {
            existing.LikedNotes = profile.LikedNotes;
            existing.AvoidedNotes = profile.AvoidedNotes;
            existing.LikedFamilies = profile.LikedFamilies;
            existing.Strength = profile.Strength;
            existing.Seasons = profile.Seasons;
            existing.QuizAnswers = profile.QuizAnswers;
            existing.UpdatedAt = profile.UpdatedAt;
        }

        await db.SaveChangesAsync(ct);
    }

    public async Task<bool> DeleteTasteAsync(Guid userId, CancellationToken ct) =>
        await db.TasteProfiles.Where(t => t.UserId == userId).ExecuteDeleteAsync(ct) > 0;

    public async Task EraseUserAsync(Guid userId, CancellationToken ct)
    {
        await db.TasteProfiles.Where(t => t.UserId == userId).ExecuteDeleteAsync(ct);
        await db.Favorites.Where(f => f.UserId == userId).ExecuteDeleteAsync(ct);
        await db.SearchHistory.Where(h => h.UserId == userId).ExecuteDeleteAsync(ct);
        await db.UsageCounters.Where(c => c.UserId == userId).ExecuteDeleteAsync(ct);
    }
}
