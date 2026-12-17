using Scentia.Contracts;
using Scentia.Library.Application;

namespace Scentia.Library.Infrastructure;

/// <summary>Library's answer to "which fragrances did this user save", for the catalog's recommendations.</summary>
public sealed class LibraryFavoriteSource(ILibraryStore store) : IFavoriteSource
{
    public async Task<IReadOnlyList<string>> GetFavoriteIdsAsync(Guid userId, int max, CancellationToken cancellationToken) =>
        (await store.ListFavoritesAsync(userId, max, cancellationToken)).Select(f => f.FragranceId).ToList();
}
