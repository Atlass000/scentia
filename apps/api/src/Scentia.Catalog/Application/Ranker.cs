using Scentia.Catalog.Domain;

namespace Scentia.Catalog.Application;

public enum Preference { Both, Niche, Designer }

public sealed record RankedFragrance(Fragrance Fragrance, double Score, IReadOnlyList<string> MatchedNoteIds);

/// <summary>
/// How well a fragrance's notes overlap the notes a visitor picked. Deliberately simple and explainable
/// (an exact note counts 3, another note of the same family counts 1); the recommendation engine replaces it later.
/// </summary>
public static class Ranker
{
    private const int Exact = 3;
    private const int SameFamily = 1;

    public static List<RankedFragrance> Rank(IEnumerable<Fragrance> candidates, IReadOnlyCollection<string> noteIds, Preference preference, NoteVocabulary vocabulary)
    {
        var wanted = noteIds.Distinct().ToList();
        if (wanted.Count == 0) return [];
        var max = wanted.Count * Exact;
        var ranked = new List<RankedFragrance>();

        foreach (var f in candidates)
        {
            if (f.Status != FragranceStatus.Published) continue;
            if (preference != Preference.Both && f.Category is { } category && category.ToString() != preference.ToString()) continue;

            var have = f.NoteIds.ToHashSet();
            var families = have.Select(vocabulary.FamilyOf).Where(x => x is not null).ToHashSet();
            var points = 0;
            var matched = new List<string>();
            foreach (var id in wanted)
            {
                if (have.Contains(id))
                {
                    points += Exact;
                    matched.Add(id);
                }
                else if (vocabulary.FamilyOf(id) is { } family && families.Contains(family))
                {
                    points += SameFamily;
                }
            }

            if (points > 0) ranked.Add(new RankedFragrance(f, Math.Round((double)points / max, 3), matched));
        }

        return ranked
            .OrderByDescending(r => r.Score)
            .ThenByDescending(r => r.Fragrance.SaveCount)
            .ThenBy(r => r.Fragrance.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }
}
