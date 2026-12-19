using Microsoft.EntityFrameworkCore;
using Scentia.Contracts;

namespace Scentia.Library.Infrastructure;

/// <summary>Library's answer to "which favorites were saved since", for rankings. Ids are used inside the job only.</summary>
public sealed class LibraryFavoriteStats(LibraryDb db) : IFavoriteStats
{
    public async Task<IReadOnlyList<SaveEvent>> GetSavesSinceAsync(DateTimeOffset since, CancellationToken cancellationToken) =>
        await db.Favorites.AsNoTracking().Where(f => f.SavedAt >= since)
            .Select(f => new SaveEvent(f.UserId, f.FragranceId, f.SavedAt)).ToListAsync(cancellationToken);
}
