using Scentia.Catalog.Domain;

namespace Scentia.Catalog.Application;

public sealed record SimilarFragrance(Fragrance Fragrance, double Score, IReadOnlyList<string> SharedNoteIds);

/// <summary>
/// "Fragrances like this one": tier-weighted Jaccard overlap of notes (80 %) plus accord overlap (20 %, only when both have accords).
/// A fragrance with fewer than three notes gives no list rather than a weak guess, and weak matches (below 0.15) are left out.
/// </summary>
public static class SimilarFragrances
{
    public const int MinNotes = 3;
    public const double MinScore = 0.15;

    public static List<SimilarFragrance> Find(Fragrance target, IEnumerable<Fragrance> candidates, int limit)
    {
        var mine = NoteWeights(target);
        if (mine.Count < MinNotes) return [];
        var myAccords = AccordVector(target);
        var result = new List<SimilarFragrance>();

        foreach (var f in candidates)
        {
            if (f.Id == target.Id || f.Status != FragranceStatus.Published) continue;
            var theirs = NoteWeights(f);
            if (theirs.Count == 0) continue;

            var keys = mine.Keys.Union(theirs.Keys).ToList();
            var min = keys.Sum(k => Math.Min(mine.GetValueOrDefault(k), theirs.GetValueOrDefault(k)));
            var maxSum = keys.Sum(k => Math.Max(mine.GetValueOrDefault(k), theirs.GetValueOrDefault(k)));
            var jaccard = maxSum == 0 ? 0 : min / maxSum;

            var theirAccords = AccordVector(f);
            var score = myAccords.Count > 0 && theirAccords.Count > 0
                ? 0.8 * jaccard + 0.2 * Cosine(myAccords, theirAccords)
                : jaccard;
            if (score < MinScore) continue;

            var shared = mine.Keys.Where(theirs.ContainsKey).ToList();
            result.Add(new SimilarFragrance(f, Math.Round(score, 3), shared));
        }

        return result
            .OrderByDescending(r => r.Score)
            .ThenByDescending(r => r.Fragrance.SaveCount)
            .ThenBy(r => r.Fragrance.Name, StringComparer.OrdinalIgnoreCase)
            .Take(limit)
            .ToList();
    }

    public static Dictionary<string, double> NoteWeights(Fragrance f) =>
        f.Notes.GroupBy(n => n.NoteId).ToDictionary(g => g.Key, g => g.Max(n => Ranker.TierFactor(n.Tier)));

    private static Dictionary<string, double> AccordVector(Fragrance f) =>
        f.Accords
            .Where(a => !string.IsNullOrWhiteSpace(a.Name))
            .GroupBy(a => TextNormalizer.Normalize(a.Name))
            .ToDictionary(g => g.Key, g => g.Max(a => a.Strength ?? 1.0));

    private static double Cosine(Dictionary<string, double> a, Dictionary<string, double> b)
    {
        var dot = a.Where(kv => b.ContainsKey(kv.Key)).Sum(kv => kv.Value * b[kv.Key]);
        var na = Math.Sqrt(a.Values.Sum(v => v * v));
        var nb = Math.Sqrt(b.Values.Sum(v => v * v));
        return na == 0 || nb == 0 ? 0 : dot / (na * nb);
    }
}
