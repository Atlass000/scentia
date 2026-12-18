using Scentia.Contracts;
using Scentia.Library.Application;

namespace Scentia.Library.Infrastructure;

/// <summary>Library's answer to "what does this user like and avoid", for the catalog's recommendations.</summary>
public sealed class LibraryTasteSource(ILibraryStore store) : ITasteSource
{
    public async Task<TastePreferences?> GetAsync(Guid userId, CancellationToken cancellationToken)
    {
        var t = await store.GetTasteAsync(userId, cancellationToken);
        return t is null ? null : new TastePreferences(t.LikedNotes, t.AvoidedNotes, t.LikedFamilies, t.Strength, t.Seasons);
    }
}
