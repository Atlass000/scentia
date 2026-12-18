using Scentia.Catalog.Domain;
using Scentia.Contracts;

namespace Scentia.Catalog.Application;

/// <summary>
/// Why a fragrance was suggested. <c>Code</c> is one of shared_notes, liked_note, liked_family, similar_to_favorite, matches_strength,
/// matches_season. <c>Estimated</c> is true when the match rests on a derived value (see Estimates) and must be shown as an estimate.
/// </summary>
public sealed record RecommendationReason(string Code, IReadOnlyList<string> Ids, bool Estimated);

public sealed record Recommendation(
    Fragrance Fragrance, double Score, IReadOnlyList<string> SharedNoteIds, IReadOnlyList<Fragrance> BecauseOf,
    IReadOnlyList<RecommendationReason> Reasons);

/// <summary>
/// "For you": builds a taste profile on every request from the user's favorites and, when there is one, the stored taste profile,
/// and ranks other fragrances by tier-weighted overlap with it. Avoided notes are hard exclusions. Every answer carries its reasons;
/// a result without a reason is dropped.
/// </summary>
public sealed class Recommender(ICatalogStore store, IFavoriteSource favorites, ITasteSource taste)
{
    public const int ProfileNotes = 12;
    public const int MaxFavoritesUsed = 50;
    public const int MaxLimit = 20;
    public const double MinScore = 0.1;
    /// <summary>One shared note is too thin a reason to recommend something (unless the whole profile is a single note).</summary>
    public const int MinSharedNotes = 2;
    public const double LikedNoteWeight = 1.5;
    public const double FamilyBonus = 0.1;
    public const double FamilyBonusCap = 0.3;
    public const double MatchBonus = 0.05;
    /// <summary>At most this many results from one house in a page, so one brand cannot fill the list.</summary>
    public const int MaxPerHouse = 2;

    public async Task<IReadOnlyList<Recommendation>> ForUserAsync(Guid userId, int limit, CancellationToken ct)
    {
        var ids = await favorites.GetFavoriteIdsAsync(userId, MaxFavoritesUsed, ct);
        var prefs = await taste.GetAsync(userId, ct);
        var saved = ids.Count == 0
            ? []
            : (await store.GetManyAsync(ids, ct)).Values.Where(f => f.Status == FragranceStatus.Published).ToList();
        var profile = Profile(saved, prefs);
        if (profile.Count == 0) return [];

        var lookup = profile.Keys.ToHashSet();
        foreach (var family in prefs?.LikedFamilies ?? [])
        {
            lookup.UnionWith(NoteVocabulary.Default.Notes.Where(n => n.Family == family).Select(n => n.Id));
        }

        lookup.ExceptWith(prefs?.AvoidedNotes ?? []);
        var candidates = await store.FindByNotesAsync(lookup.ToList(), 500, ct);
        return Recommend(saved, candidates, profile, limit, prefs);
    }

    /// <summary>Favorites only (the first version of "For you").</summary>
    public static Dictionary<string, double> Profile(IEnumerable<Fragrance> saved) => Profile(saved, null);

    /// <summary>
    /// Favorites count their notes by tier; liked notes weigh <see cref="LikedNoteWeight"/> each; avoided notes are removed. Keeps the
    /// strongest <see cref="ProfileNotes"/>. A liked family adds no note weight, it is scored separately.
    /// </summary>
    public static Dictionary<string, double> Profile(IEnumerable<Fragrance> saved, TastePreferences? prefs)
    {
        var totals = new Dictionary<string, double>();
        foreach (var f in saved)
        {
            foreach (var (note, weight) in SimilarFragrances.NoteWeights(f))
            {
                totals[note] = totals.GetValueOrDefault(note) + weight;
            }
        }

        foreach (var note in prefs?.LikedNotes ?? []) totals[note] = totals.GetValueOrDefault(note) + LikedNoteWeight;
        foreach (var note in prefs?.AvoidedNotes ?? []) totals.Remove(note);

        return totals.OrderByDescending(kv => kv.Value).ThenBy(kv => kv.Key, StringComparer.Ordinal)
            .Take(ProfileNotes).ToDictionary(kv => kv.Key, kv => kv.Value);
    }

    public static List<Recommendation> Recommend(IReadOnlyCollection<Fragrance> saved, IEnumerable<Fragrance> candidates, Dictionary<string, double> profile, int limit) =>
        Recommend(saved, candidates, profile, limit, null);

    public static List<Recommendation> Recommend(
        IReadOnlyCollection<Fragrance> saved, IEnumerable<Fragrance> candidates, Dictionary<string, double> profile, int limit, TastePreferences? prefs)
    {
        var vocabulary = NoteVocabulary.Default;
        var savedIds = saved.Select(f => f.Id).ToHashSet();
        var total = profile.Values.Sum();
        var avoided = (prefs?.AvoidedNotes ?? []).ToHashSet();
        var likedFamilies = (prefs?.LikedFamilies ?? []).ToHashSet();
        var likedNotes = (prefs?.LikedNotes ?? []).ToHashSet();
        Intensity? wantedStrength = prefs?.Strength switch
        {
            "light" => Intensity.Light,
            "moderate" => Intensity.Moderate,
            "strong" => Intensity.Strong,
            _ => null,
        };
        var wantedSeasons = (prefs?.Seasons ?? [])
            .Select(s => Enum.TryParse<Season>(s, true, out var v) ? (Season?)v : null).Where(s => s is not null).Select(s => s!.Value).ToHashSet();
        var result = new List<Recommendation>();

        foreach (var f in candidates)
        {
            if (savedIds.Contains(f.Id) || f.Status != FragranceStatus.Published) continue;
            if (f.NoteIds.Any(avoided.Contains)) continue;

            // Strength and season only narrow when we know the value; unknown stays in, never guessed.
            var intensity = Estimates.IntensityOf(f);
            if (wantedStrength is not null && intensity is not null && intensity != wantedStrength) continue;
            var seasons = Estimates.SeasonsOf(f, vocabulary);
            if (wantedSeasons.Count > 0 && seasons.Count > 0 && !seasons.Overlaps(wantedSeasons)) continue;

            var theirs = SimilarFragrances.NoteWeights(f);
            var shared = profile.Keys.Where(theirs.ContainsKey).ToList();
            var familyHits = f.NoteIds.Where(n => likedFamilies.Contains(vocabulary.FamilyOf(n) ?? "")).Distinct().ToList();
            var enough = shared.Count >= Math.Min(MinSharedNotes, profile.Count) || familyHits.Count >= MinSharedNotes;
            if (!enough) continue;

            var score = (total > 0 ? shared.Sum(n => profile[n] * theirs[n]) / total : 0)
                + Math.Min(FamilyBonusCap, familyHits.Count * FamilyBonus);
            var strengthMatch = wantedStrength is not null && intensity == wantedStrength;
            var seasonMatch = wantedSeasons.Count > 0 && seasons.Overlaps(wantedSeasons);
            if (strengthMatch) score += MatchBonus;
            if (seasonMatch) score += MatchBonus;
            score = Math.Min(1, score);
            if (score < MinScore) continue;

            var because = saved
                .Select(s => (Favorite: s, Overlap: SimilarFragrances.NoteWeights(s).Keys.Count(shared.Contains)))
                .Where(x => x.Overlap > 0)
                .OrderByDescending(x => x.Overlap).ThenBy(x => x.Favorite.Name, StringComparer.OrdinalIgnoreCase)
                .Take(2).Select(x => x.Favorite).ToList();

            var reasons = new List<RecommendationReason>();
            var likedShared = shared.Where(likedNotes.Contains).ToList();
            if (likedShared.Count > 0) reasons.Add(new("liked_note", likedShared, false));
            var otherShared = shared.Where(n => !likedNotes.Contains(n)).ToList();
            if (otherShared.Count > 0) reasons.Add(new("shared_notes", otherShared, false));
            if (because.Count > 0) reasons.Add(new("similar_to_favorite", because.Select(b => b.Id).ToList(), false));
            var familyIds = familyHits.Select(n => vocabulary.FamilyOf(n)!).Distinct().OrderBy(x => x, StringComparer.Ordinal).ToList();
            if (familyIds.Count > 0) reasons.Add(new("liked_family", familyIds, false));
            if (strengthMatch) reasons.Add(new("matches_strength", [prefs!.Strength!], true));
            if (seasonMatch) reasons.Add(new("matches_season", seasons.Intersect(wantedSeasons).OrderBy(x => x).Select(x => x.ToString().ToLowerInvariant()).ToList(), true));
            if (reasons.Count == 0) continue;

            result.Add(new Recommendation(f, Math.Round(score, 3), shared, because, reasons));
        }

        var perHouse = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var picked = new List<Recommendation>();
        foreach (var r in result
            .OrderByDescending(r => r.Score)
            .ThenByDescending(r => r.Fragrance.SaveCount)
            .ThenBy(r => r.Fragrance.Name, StringComparer.OrdinalIgnoreCase))
        {
            var count = perHouse.GetValueOrDefault(r.Fragrance.House);
            if (count >= MaxPerHouse) continue;
            perHouse[r.Fragrance.House] = count + 1;
            picked.Add(r);
            if (picked.Count == limit) break;
        }

        return picked;
    }
}
