using Microsoft.EntityFrameworkCore;
using Scentia.Catalog.Application;
using Scentia.Catalog.Domain;

namespace Scentia.Catalog.Infrastructure;

public sealed record MirrorCounts(int Brands, int Fragrances, int Variants, int Provenance);

/// <summary>
/// Adds v2 rows for v1 records that have none (brand, fragrance, variant, provenance per sourced field). It never changes a row
/// that already exists, because an admin may have edited it. Used by the migration job and by on-demand ingestion.
/// </summary>
public static class V2Mirror
{
    public static async Task<MirrorCounts> AddMissingAsync(
        CatalogDb db, IReadOnlyList<Fragrance> batch, DateTimeOffset now, RecordStatus newStatus, CancellationToken ct)
    {
        int brands = 0, fragrances = 0, variants = 0, provenance = 0;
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
                db.Brands.Add(new Brand { Id = f.HouseSlug, Name = f.House, Status = newStatus, CreatedAt = now, UpdatedAt = now });
                brands++;
            }

            if (haveFragrances.Add(f.Id))
            {
                db.FragrancesV2.Add(new FragranceV2
                {
                    Id = f.Id, BrandId = f.HouseSlug, Name = f.Name, Year = f.Year, Family = f.Family, Gender = f.Gender,
                    Category = f.Category, Description = f.Description,
                    SearchKey = TextNormalizer.Normalize(f.House + " " + f.Name),
                    Status = f.Status == FragranceStatus.Hidden ? RecordStatus.Hidden : newStatus,
                    CreatedAt = f.CreatedAt == default ? now : f.CreatedAt, UpdatedAt = now,
                });
                fragrances++;
            }

            var variantId = VariantId(f);
            if (haveVariants.Add(variantId))
            {
                db.Variants.Add(new Variant { Id = variantId, FragranceId = f.Id, Concentration = f.Concentration, LaunchYear = f.Year });
                variants++;
            }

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

        return new MirrorCounts(brands, fragrances, variants, provenance);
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
