using Microsoft.EntityFrameworkCore;
using Scentia.Catalog.Application;
using Scentia.Catalog.Domain;

namespace Scentia.Catalog.Infrastructure;

public sealed class EfCatalogStore(CatalogDb db, TimeProvider clock) : ICatalogStore
{
    public async Task<List<Fragrance>> FindByNotesAsync(IReadOnlyCollection<string> noteIds, int limit, CancellationToken ct)
    {
        var wanted = noteIds.ToArray();
        var ids = await db.FragranceNotes.AsNoTracking()
            .Where(n => wanted.Contains(n.NoteId))
            .Select(n => n.FragranceId)
            .Distinct()
            .Take(limit)
            .ToArrayAsync(ct);
        return await db.Fragrances.AsNoTracking()
            .Include(f => f.Notes).Include(f => f.Accords)
            .Where(f => ids.Contains(f.Id) && f.Status == FragranceStatus.Published)
            .AsSplitQuery()
            .ToListAsync(ct);
    }

    public async Task<Dictionary<string, Fragrance>> GetManyAsync(IReadOnlyCollection<string> ids, CancellationToken ct)
    {
        var wanted = ids.ToArray();
        var list = await db.Fragrances.AsNoTracking()
            .Include(f => f.Notes).Include(f => f.Accords).Include(f => f.Sources)
            .Where(f => wanted.Contains(f.Id))
            .AsSplitQuery()
            .ToListAsync(ct);
        return list.ToDictionary(f => f.Id);
    }

    public async Task<IReadOnlyList<string>> ListPublishedIdsAsync(int limit, CancellationToken ct) =>
        await db.Fragrances.AsNoTracking().Where(f => f.Status == FragranceStatus.Published)
            .OrderBy(f => f.Id).Select(f => f.Id).Take(limit).ToListAsync(ct);

    public Task<Fragrance?> GetPublishedAsync(string id, CancellationToken ct) =>
        db.Fragrances.AsNoTracking()
            .Include(f => f.Notes).Include(f => f.Accords).Include(f => f.Sources)
            .AsSplitQuery()
            .FirstOrDefaultAsync(f => f.Id == id && f.Status == FragranceStatus.Published, ct);

    public async Task SaveAsync(IReadOnlyCollection<Fragrance> records, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        try
        {
            // One writer at a time: two searches enriching the same perfume would otherwise deadlock.
            await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(7301)", ct);
            foreach (var f in records)
            {
                // Replace the whole record (children cascade); Merge already carried over what must be kept.
                await db.Fragrances.Where(x => x.Id == f.Id).ExecuteDeleteAsync(ct);
                db.Fragrances.Add(f);
            }

            await db.SaveChangesAsync(ct);

            // F2 ingestion: a record fetched on demand also enters the v2 tables as a draft, with provenance, for admin review.
            await V2Mirror.AddMissingAsync(db, records.ToList(), clock.GetUtcNow(), RecordStatus.Draft, ct);
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
        }
        catch (DbUpdateException)
        {
            // Another request stored the same record at the same moment; its copy is as good as ours.
            db.ChangeTracker.Clear();
        }
    }

    public async Task<IReadOnlyList<string>?> CacheGetAsync(string key, DateTimeOffset now, CancellationToken ct)
    {
        var entry = await db.SourceCache.AsNoTracking().FirstOrDefaultAsync(c => c.Key == key && c.ExpiresAt > now, ct);
        return entry?.CatalogIds;
    }

    public async Task CacheSetAsync(string key, IReadOnlyList<string> ids, DateTimeOffset expiresAt, CancellationToken ct)
    {
        var idArray = ids.ToArray();
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"""
             INSERT INTO catalog.source_cache ("Key", "CatalogIds", "ExpiresAt")
             VALUES ({key}, {idArray}, {expiresAt})
             ON CONFLICT ("Key") DO UPDATE SET "CatalogIds" = EXCLUDED."CatalogIds", "ExpiresAt" = EXCLUDED."ExpiresAt"
             """, ct);
    }
}
