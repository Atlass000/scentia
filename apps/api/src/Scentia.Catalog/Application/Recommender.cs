using Scentia.Catalog.Domain;
using Scentia.Contracts;

namespace Scentia.Catalog.Application;

public sealed record Recommendation(Fragrance Fragrance, double Score, IReadOnlyList<string> SharedNoteIds, IReadOnlyList<Fragrance> BecauseOf);

/// <summary>
/// "For you": builds a taste profile from the user's favorites on every request (nothing is stored) and ranks other fragrances by
/// tier-weighted overlap with it. Each answer says which favorites it is closest to.
/// </summary>
public sealed class Recommender(ICatalogStore store, IFavoriteSource favorites)
{
    public const int ProfileNotes = 12;
    public const int MaxFavoritesUsed = 50;
    public const int MaxLimit = 20;
    public const double MinScore = 0.1;
    /// <summary>One shared note is too thin a reason to recommend something (unless the whole profile is a single note).</summary>
    public const int MinSharedNotes = 2;

    public async Task<IReadOnlyList<Recommendation>> ForUserAsync(Guid userId, int limit, CancellationToken ct)
    {
        var ids = await favorites.GetFavoriteIdsAsync(userId, MaxFavoritesUsed, ct);
        if (ids.Count == 0) return [];
        var saved = (await store.GetManyAsync(ids, ct)).Values.Where(f => f.Status == FragranceStatus.Published).ToList();
        var profile = Profile(saved);
        if (profile.Count == 0) return [];

        var candidates = await store.FindByNotesAsync(profile.Keys.ToList(), 500, ct);
        return Recommend(saved, candidates, profile, limit);
    }

    /// <summary>Note weights: each favorite counts its notes by tier, summed over favorites, keeping the strongest <see cref="ProfileNotes"/>.</summary>
    public static Dictionary<string, double> Profile(IEnumerable<Fragrance> saved)
    {
        var totals = new Dictionary<string, double>();
        foreach (var f in saved)
        {
            foreach (var (note, weight) in SimilarFragrances.NoteWeights(f))
            {
                totals[note] = totals.GetValueOrDefault(note) + weight;
            }
        }

        return totals.OrderByDescending(kv => kv.Value).ThenBy(kv => kv.Key, StringComparer.Ordinal)
            .Take(ProfileNotes).ToDictionary(kv => kv.Key, kv => kv.Value);
    }

    public static List<Recommendation> Recommend(IReadOnlyCollection<Fragrance> saved, IEnumerable<Fragrance> candidates, Dictionary<string, double> profile, int limit)
    {
        var savedIds = saved.Select(f => f.Id).ToHashSet();
        var total = profile.Values.Sum();
        var result = new List<Recommendation>();

        foreach (var f in candidates)
        {
            if (savedIds.Contains(f.Id) || f.Status != FragranceStatus.Published) continue;
            var theirs = SimilarFragrances.NoteWeights(f);
            var shared = profile.Keys.Where(theirs.ContainsKey).ToList();
            if (shared.Count < Math.Min(MinSharedNotes, profile.Count)) continue;
            var score = shared.Sum(n => profile[n] * theirs[n]) / total;
            if (score < MinScore) continue;

            var because = saved
                .Select(s => (Favorite: s, Overlap: SimilarFragrances.NoteWeights(s).Keys.Count(shared.Contains)))
                .Where(x => x.Overlap > 0)
                .OrderByDescending(x => x.Overlap).ThenBy(x => x.Favorite.Name, StringComparer.OrdinalIgnoreCase)
                .Take(2).Select(x => x.Favorite).ToList();
            result.Add(new Recommendation(f, Math.Round(score, 3), shared, because));
        }

        return result
            .OrderByDescending(r => r.Score)
            .ThenByDescending(r => r.Fragrance.SaveCount)
            .ThenBy(r => r.Fragrance.Name, StringComparer.OrdinalIgnoreCase)
            .Take(limit)
            .ToList();
    }
}
