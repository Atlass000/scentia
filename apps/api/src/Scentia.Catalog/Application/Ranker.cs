using Scentia.Catalog.Domain;

namespace Scentia.Catalog.Application;

public enum Preference { Both, Niche, Designer }

public sealed record RankedFragrance(Fragrance Fragrance, double Score, IReadOnlyList<string> MatchedNoteIds);

/// <summary>What a visitor asked for. Notes to avoid are a hard exclusion; intensity and season are filters on estimated values.</summary>
public sealed record SearchCriteria(
    IReadOnlyCollection<string> NoteIds,
    Preference Preference = Preference.Both,
    IReadOnlyCollection<string>? AvoidNoteIds = null,
    Intensity? Intensity = null,
    Season? Season = null);

/// <summary>
/// How well a fragrance's notes overlap the notes a visitor picked. Explainable on purpose:
/// an exact note counts 3 points times a tier factor (top 0.8, heart and base 1.0, untiered 0.9), another note of the same family counts 1,
/// and matching accords can add up to 10 %. Without accord data the accord share is neutral (equal to the note score), so missing data costs nothing.
/// </summary>
public static class Ranker
{
    private const int Exact = 3;
    private const int SameFamily = 1;
    private const double AccordWeight = 0.1;

    public static double TierFactor(Tier tier) => tier switch
    {
        Tier.Top => 0.8,
        Tier.Heart => 1.0,
        Tier.Base => 1.0,
        _ => 0.9,
    };

    public static List<RankedFragrance> Rank(IEnumerable<Fragrance> candidates, IReadOnlyCollection<string> noteIds, Preference preference, NoteVocabulary vocabulary) =>
        Rank(candidates, new SearchCriteria(noteIds, preference), vocabulary);

    public static List<RankedFragrance> Rank(IEnumerable<Fragrance> candidates, SearchCriteria criteria, NoteVocabulary vocabulary)
    {
        var wanted = criteria.NoteIds.Distinct().ToList();
        if (wanted.Count == 0) return [];
        var avoid = (criteria.AvoidNoteIds ?? []).ToHashSet();
        var max = wanted.Count * Exact;
        var wantedFamilies = wanted.Select(vocabulary.FamilyOf).Where(x => x is not null).Cast<string>().ToHashSet();
        var ranked = new List<RankedFragrance>();

        foreach (var f in candidates)
        {
            if (f.Status != FragranceStatus.Published) continue;
            if (criteria.Preference != Preference.Both && f.Category is { } category && category.ToString() != criteria.Preference.ToString()) continue;

            var have = f.NoteIds.ToHashSet();
            if (avoid.Count > 0 && have.Overlaps(avoid)) continue;
            if (criteria.Intensity is { } wantedIntensity && Estimates.IntensityOf(f) is { } intensity && intensity != wantedIntensity) continue;
            if (criteria.Season is { } wantedSeason && Estimates.SeasonsOf(f, vocabulary) is { Count: > 0 } seasons && !seasons.Contains(wantedSeason)) continue;

            var families = have.Select(vocabulary.FamilyOf).Where(x => x is not null).ToHashSet();
            var tiers = f.Notes.GroupBy(n => n.NoteId).ToDictionary(g => g.Key, g => g.Max(n => TierFactor(n.Tier)));
            var points = 0d;
            var matched = new List<string>();
            foreach (var id in wanted)
            {
                if (have.Contains(id))
                {
                    points += Exact * tiers.GetValueOrDefault(id, 0.9);
                    matched.Add(id);
                }
                else if (vocabulary.FamilyOf(id) is { } family && families.Contains(family))
                {
                    points += SameFamily;
                }
            }

            if (points <= 0) continue;
            var noteScore = points / max;
            var accordFamilies = Estimates.AccordFamilies(f);
            var accordScore = accordFamilies.Count == 0 || wantedFamilies.Count == 0
                ? noteScore
                : (double)wantedFamilies.Count(accordFamilies.Contains) / wantedFamilies.Count;
            ranked.Add(new RankedFragrance(f, Math.Round((1 - AccordWeight) * noteScore + AccordWeight * accordScore, 3), matched));
        }

        return ranked
            .OrderByDescending(r => r.Score)
            .ThenByDescending(r => r.Fragrance.SaveCount)
            .ThenBy(r => r.Fragrance.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }
}
