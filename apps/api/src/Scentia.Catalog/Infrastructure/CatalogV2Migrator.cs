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

            var ids = batch.Select(f => f.Id).ToList();
            var variantIds = batch.Select(VariantId).ToList();
            var brandIds = batch.Select(f => f.HouseSlug).Distinct().ToList();
            var haveBrands = (await db.Brands.Where(b => brandIds.Contains(b.Id)).Select(b => b.Id).ToListAsync(ct)).ToHashSet();
            var haveFragrances = (await db.FragrancesV2.Where(f => ids.Contains(f.Id)).Select(f => f.Id).ToListAsync(ct)).ToHashSet();
            var haveVariants = (await db.Variants.Where(v => variantIds.Contains(v.Id)).Select(v => v.Id).ToListAsync(ct)).ToHashSet();
            var haveProvenance = (await db.Provenances.Where(p => p.Entity == "fragrance" && ids.Contains(p.EntityId))
                .Select(p => p.EntityId + "|" + p.Field + "|" + p.Source).ToListAsync(ct)).ToHashSet();

            foreach (var f in batch)
            {
                if (haveBrands.Add(f.HouseSlug))
                {
                    db.Brands.Add(new Brand { Id = f.HouseSlug, Name = f.House, Status = RecordStatus.Published, CreatedAt = now, UpdatedAt = now });
                    brands++;
                }

                if (haveFragrances.Add(f.Id))
                {
                    db.FragrancesV2.Add(new FragranceV2
                    {
                        Id = f.Id, BrandId = f.HouseSlug, Name = f.Name, Year = f.Year, Family = f.Family, Gender = f.Gender,
                        Category = f.Category, Description = f.Description,
                        Status = f.Status == FragranceStatus.Hidden ? RecordStatus.Hidden : RecordStatus.Published,
                        CreatedAt = f.CreatedAt, UpdatedAt = now,
                    });
                    fragrances++;
                }

                var variantId = VariantId(f);
                if (haveVariants.Add(variantId))
                {
                    db.Variants.Add(new Variant { Id = variantId, FragranceId = f.Id, Concentration = f.Concentration, LaunchYear = f.Year });
                    variants++;
                }

                if (f.Sources.Count == 0) withoutSource++;
                foreach (var source in f.Sources)
                {
                    foreach (var field in FieldsOf(f))
                    {
                        if (!haveProvenance.Add($"{f.Id}|{field}|{source.Source}")) continue;
                        db.Provenances.Add(new Provenance
                        {
                            Entity = "fragrance", EntityId = f.Id, Field = field, Source = source.Source, SourceId = source.SourceId,
                            Url = source.Url, License = source.License, FetchedAt = source.FetchedAt,
                        });
                        provenance++;
                    }
                }
            }

            await db.SaveChangesAsync(ct);
            db.ChangeTracker.Clear();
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

    private static string VariantId(Fragrance f) =>
        $"{f.Id}--{(string.IsNullOrWhiteSpace(f.Concentration) ? "unspecified" : TextNormalizer.Slugify(f.Concentration))}";

    private static IEnumerable<string> FieldsOf(Fragrance f)
    {
        yield return "name";
        yield return "brand";
        if (f.Year is not null) yield return "year";
        if (f.Concentration is not null) yield return "concentration";
        if (f.Gender is not null) yield return "gender";
        if (f.Category is not null) yield return "category";
        if (f.Family is not null) yield return "family";
        if (f.Description is not null) yield return "description";
    }
}
