using Microsoft.EntityFrameworkCore;
using Scentia.Catalog.Application;
using Scentia.Catalog.Domain;

namespace Scentia.Catalog.Infrastructure;

/// <summary>Reads the v2 tables. Hidden records never appear; drafts do (owner decision, F2) and are marked as not yet reviewed.</summary>
public sealed class CatalogBrowseService(CatalogDb db) : ICatalogBrowse
{
    private IQueryable<FragranceV2> Visible() =>
        db.FragrancesV2.AsNoTracking().Where(f => f.Status == RecordStatus.Published || f.Status == RecordStatus.Draft);

    public async Task<CatalogPage> SearchAsync(CatalogQuery query, CancellationToken ct)
    {
        var page = Math.Clamp(query.Page, 1, ICatalogBrowse.MaxPage);
        var q = Visible();

        // Every word must appear in "brand name" (normalised). Words are escaped so % and _ are plain characters.
        foreach (var word in TextNormalizer.Normalize(query.Text).Split(' ', StringSplitOptions.RemoveEmptyEntries).Take(6))
        {
            var pattern = "%" + word.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_") + "%";
            q = q.Where(f => EF.Functions.Like(f.SearchKey, pattern, "\\"));
        }

        if (!string.IsNullOrEmpty(query.Brand)) q = q.Where(f => f.BrandId == query.Brand);
        if (!string.IsNullOrEmpty(query.Family)) q = q.Where(f => f.Family == query.Family);
        if (query.Gender is { } g) q = q.Where(f => f.Gender == g);
        if (!string.IsNullOrEmpty(query.NoteId))
        {
            var note = query.NoteId;
            q = q.Where(f => db.FragranceNotes.Any(n => n.FragranceId == f.Id && n.NoteId == note));
        }

        var total = await q.CountAsync(ct);
        var rows = await q.OrderBy(f => f.SearchKey).ThenBy(f => f.Id)
            .Skip((page - 1) * ICatalogBrowse.PageSize).Take(ICatalogBrowse.PageSize)
            .Select(f => new { f.Id, f.Name, f.BrandId, f.Year, f.Family, f.Gender, f.Status }).ToListAsync(ct);
        var brandIds = rows.Select(r => r.BrandId).Distinct().ToArray();
        var brands = await db.Brands.AsNoTracking().Where(b => brandIds.Contains(b.Id)).ToDictionaryAsync(b => b.Id, b => b.Name, ct);
        return new CatalogPage(
            rows.Select(r => new CatalogItem(r.Id, r.Name, brands.GetValueOrDefault(r.BrandId, r.BrandId), r.BrandId, r.Year, r.Family,
                r.Gender?.ToString().ToLowerInvariant(), r.Status == RecordStatus.Published)).ToList(),
            page, ICatalogBrowse.PageSize, total);
    }

    public async Task<IReadOnlyList<BrandItem>> BrandsAsync(CancellationToken ct)
    {
        var counts = await Visible().GroupBy(f => f.BrandId).Select(g => new { Id = g.Key, Count = g.Count() }).ToListAsync(ct);
        var names = await db.Brands.AsNoTracking().ToDictionaryAsync(b => b.Id, b => b.Name, ct);
        return counts.Select(c => new BrandItem(c.Id, names.GetValueOrDefault(c.Id, c.Id), c.Count)).OrderBy(b => b.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    public async Task<BrandItem?> BrandAsync(string slug, CancellationToken ct)
    {
        var brand = await db.Brands.AsNoTracking().SingleOrDefaultAsync(b => b.Id == slug, ct);
        if (brand is null) return null;
        var count = await Visible().CountAsync(f => f.BrandId == slug, ct);
        return count == 0 ? null : new BrandItem(brand.Id, brand.Name, count);
    }

    public async Task<SitemapData> SitemapAsync(int limit, CancellationToken ct)
    {
        var published = db.FragrancesV2.AsNoTracking().Where(f => f.Status == RecordStatus.Published);
        var fragrances = await published.OrderBy(f => f.Id).Take(limit).Select(f => new SitemapEntry(f.Id, f.UpdatedAt)).ToListAsync(ct);
        var brands = await published.Select(f => f.BrandId).Distinct().OrderBy(b => b).Take(limit).ToListAsync(ct);
        return new SitemapData(fragrances, brands);
    }
}
