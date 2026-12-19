using Microsoft.EntityFrameworkCore;
using Scentia.Catalog.Domain;
using Scentia.Contracts;

namespace Scentia.Catalog.Infrastructure;

/// <summary>Lets other modules ask for published fragrances without knowing the catalog's tables.</summary>
public sealed class CatalogFragranceLookup(CatalogDb db) : IFragranceLookup
{
    public async Task<IReadOnlyDictionary<string, FragranceSummary>> GetSummariesAsync(IReadOnlyCollection<string> ids, CancellationToken cancellationToken)
    {
        var wanted = ids.Take(500).ToArray();
        var rows = await db.Fragrances.AsNoTracking()
            .Where(f => wanted.Contains(f.Id) && f.Status == FragranceStatus.Published)
            .Select(f => new FragranceSummary(f.Id, f.Name, f.House, f.Family, f.HouseSlug))
            .ToListAsync(cancellationToken);
        return rows.ToDictionary(r => r.Id);
    }
}
