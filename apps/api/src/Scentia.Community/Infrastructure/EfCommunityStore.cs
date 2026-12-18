using Microsoft.EntityFrameworkCore;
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

    public async Task<IReadOnlyList<Rating>> GetUserRatingsAsync(Guid userId, CancellationToken ct) =>
        await db.Ratings.AsNoTracking().Where(r => r.UserId == userId).OrderBy(r => r.CreatedAt).ToListAsync(ct);

    public async Task EraseUserAsync(Guid userId, CancellationToken ct) =>
        await db.Ratings.Where(r => r.UserId == userId).ExecuteDeleteAsync(ct);
}

public sealed class CommunityHealth(CommunityDb db) : Scentia.Contracts.IModuleHealth
{
    public async Task<Scentia.Contracts.ModuleHealth> CheckAsync(CancellationToken ct) => await ModuleHealthCheck.RunAsync("community", db, ct);
}
