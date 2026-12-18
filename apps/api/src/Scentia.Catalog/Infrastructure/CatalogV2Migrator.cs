using Microsoft.EntityFrameworkCore;
using Scentia.Catalog.Application;
using Scentia.Catalog.Domain;
using Scentia.Contracts;

namespace Scentia.Catalog.Infrastructure;

/// <summary>
/// F2 migrate step: copies v1 rows into the v2 tables and writes provenance from <c>fragrance_sources</c>.
/// Never invents data: a field the v1 row does not have stays empty, and a record without a source is only reported.
/// </summary>
public sealed class CatalogV2Migrator(CatalogDb db, TimeProvider clock) : ICatalogQuality
{
    private const int Batch = 500;

    public async Task<V2MigrationResult> MigrateToV2Async(CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        int scanned = 0, fragrances = 0, variants = 0, brands = 0, provenance = 0, withoutSource = 0;

        while (true)
        {
            var batch = await db.Fragrances.AsNoTracking().Include(f => f.Sources)
                .OrderBy(f => f.Id).Skip(scanned).Take(Batch).ToListAsync(ct);
            if (batch.Count == 0) break;
            scanned += batch.Count;

            var added = await V2Mirror.AddMissingAsync(db, batch, now, RecordStatus.Published, ct);
            fragrances += added.Fragrances;
            variants += added.Variants;
            brands += added.Brands;
            provenance += added.Provenance;
            withoutSource += batch.Count(f => f.Sources.Count == 0);

            await db.SaveChangesAsync(ct);
            db.ChangeTracker.Clear();
        }

        // Rows copied before the search key existed get theirs now.
        var keyless = await db.FragrancesV2.Where(f => f.SearchKey == "").Include(f => f.Variants).ToListAsync(ct);
        if (keyless.Count > 0)
        {
            var brandNames = await db.Brands.AsNoTracking().ToDictionaryAsync(b => b.Id, b => b.Name, ct);
            foreach (var f in keyless) f.SearchKey = TextNormalizer.Normalize(brandNames.GetValueOrDefault(f.BrandId, f.BrandId) + " " + f.Name);
            await db.SaveChangesAsync(ct);
        }

        return new V2MigrationResult(scanned, fragrances, variants, brands, provenance, withoutSource);
    }

    public async Task<QualityReport> ReportAsync(CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var v1 = await db.Fragrances.AsNoTracking().Select(f => new { f.Id, f.UnmappedNotes }).ToListAsync(ct);
        var v2 = await db.FragrancesV2.AsNoTracking().Select(f => new { f.Id, f.BrandId, f.Name }).ToListAsync(ct);
        var v2Ids = v2.Select(f => f.Id).ToHashSet();
        var sourced = (await db.Provenances.AsNoTracking().Where(p => p.Entity == "fragrance").Select(p => p.EntityId).Distinct().ToListAsync(ct)).ToHashSet();
        var duplicates = v2.GroupBy(f => (f.BrandId, Name: TextNormalizer.Normalize(f.Name))).Where(g => g.Count() > 1)
            .Select(g => (IReadOnlyList<string>)g.Select(f => f.Id).Order().ToList()).ToList();

        return new QualityReport(
            v1.Count,
            v2.Count,
            v1.Count(f => !v2Ids.Contains(f.Id)),
            v2.Where(f => !sourced.Contains(f.Id)).Select(f => f.Id).Order().Take(200).ToList(),
            duplicates.Take(200).ToList(),
            v1.Count(f => f.UnmappedNotes.Count > 0),
            await db.SourceCache.CountAsync(c => c.ExpiresAt < now, ct));
    }
}
