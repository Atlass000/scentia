using Microsoft.EntityFrameworkCore;
using Scentia.Catalog.Application;
using Scentia.Catalog.Domain;

namespace Scentia.Catalog.Infrastructure;

/// <summary>
/// F2 read switch (<c>Catalog:ModelV2</c>). Reads still start from the v1 row, which holds notes, accords and sources, and
/// the v2 row then supplies the descriptive fields and the review status. A v1 record without a v2 row is shown as before,
/// so switching the flag on before the migration has run changes nothing. Writes go to v1 unchanged (slice 4 moves them).
/// </summary>
public sealed class V2OverlayCatalogStore(EfCatalogStore inner, CatalogDb db) : ICatalogStore
{
    public async Task<List<Fragrance>> FindByNotesAsync(IReadOnlyCollection<string> noteIds, int limit, CancellationToken ct) =>
        (await Overlay(await inner.FindByNotesAsync(noteIds, limit, ct), ct)).Where(f => f.Status == FragranceStatus.Published).ToList();

    public async Task<Dictionary<string, Fragrance>> GetManyAsync(IReadOnlyCollection<string> ids, CancellationToken ct)
    {
        var list = await Overlay((await inner.GetManyAsync(ids, ct)).Values.ToList(), ct);
        return list.ToDictionary(f => f.Id);
    }

    public Task<IReadOnlyList<string>> ListPublishedIdsAsync(int limit, CancellationToken ct) => inner.ListPublishedIdsAsync(limit, ct);

    public async Task<Fragrance?> GetPublishedAsync(string id, CancellationToken ct)
    {
        // A merged duplicate still opens, as the record it was folded into.
        var into = await db.Aliases.AsNoTracking().Where(a => a.FromId == id).Select(a => a.IntoId).FirstOrDefaultAsync(ct);
        id = into ?? id;
        return (await Overlay(await inner.GetPublishedAsync(id, ct) is { } f ? [f] : [], ct)).FirstOrDefault(f => f.Status == FragranceStatus.Published);
    }

    public Task SaveAsync(IReadOnlyCollection<Fragrance> records, CancellationToken ct) => inner.SaveAsync(records, ct);

    public Task<IReadOnlyList<string>?> CacheGetAsync(string key, DateTimeOffset now, CancellationToken ct) => inner.CacheGetAsync(key, now, ct);

    public Task CacheSetAsync(string key, IReadOnlyList<string> ids, DateTimeOffset expiresAt, CancellationToken ct) => inner.CacheSetAsync(key, ids, expiresAt, ct);

    private async Task<List<Fragrance>> Overlay(List<Fragrance> records, CancellationToken ct)
    {
        if (records.Count == 0) return records;
        var ids = records.Select(f => f.Id).ToArray();
        var v2 = await db.FragrancesV2.AsNoTracking().Where(f => ids.Contains(f.Id)).ToDictionaryAsync(f => f.Id, ct);
        var brandIds = v2.Values.Select(f => f.BrandId).Distinct().ToArray();
        var brands = await db.Brands.AsNoTracking().Where(b => brandIds.Contains(b.Id)).ToDictionaryAsync(b => b.Id, ct);

        var result = new List<Fragrance>(records.Count);
        foreach (var f in records)
        {
            if (!v2.TryGetValue(f.Id, out var row))
            {
                result.Add(f);
                continue;
            }

            // Drafts fetched on demand are shown (owner decision, F2); only a hidden v2 record leaves public reads.
            if (row.Status == RecordStatus.Hidden) f.Status = FragranceStatus.Hidden;
            f.Name = row.Name;
            f.Year = row.Year;
            f.Family = row.Family;
            f.Gender = row.Gender;
            f.Category = row.Category;
            f.Description = row.Description;
            if (brands.TryGetValue(row.BrandId, out var brand)) f.House = brand.Name;
            result.Add(f);
        }

        return result;
    }
}
