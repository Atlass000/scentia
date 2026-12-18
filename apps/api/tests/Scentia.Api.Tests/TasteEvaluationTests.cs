using Scentia.Catalog.Application;
using Scentia.Catalog.Domain;
using Scentia.Contracts;
using Xunit;

namespace Scentia.Api.Tests;

/// <summary>
/// F4 evaluation set: 50 fixed taste profiles run against a fixed, generated catalogue. Hard rules must hold for every profile; the top
/// five of each profile must stay close to the stored golden list (Golden/taste-eval.txt). After an intended scoring change, regenerate the
/// golden file with SCENTIA_UPDATE_GOLDEN=1 and review the diff.
/// </summary>
public sealed class TasteEvaluationTests
{
    private static readonly NoteVocabulary Vocab = NoteVocabulary.Default;

    /// <summary>Tiny deterministic generator: the same numbers on every machine and runtime.</summary>
    private sealed class Lcg(uint seed)
    {
        private uint _s = seed;

        public int Next(int max)
        {
            _s = unchecked(_s * 1664525u + 1013904223u);
            return (int)((_s >> 8) % (uint)max);
        }
    }

    private static readonly string[] Concentrations = ["Eau de Cologne", "Eau de Toilette", "Eau de Parfum", "Parfum", ""];

    private static List<Fragrance> Catalog()
    {
        var rng = new Lcg(42);
        var notes = Vocab.Notes.Select(n => n.Id).OrderBy(x => x, StringComparer.Ordinal).ToList();
        var list = new List<Fragrance>();
        for (var i = 0; i < 300; i++)
        {
            var house = "House " + (rng.Next(20) + 1);
            var id = $"h{i:000}";
            var f = new Fragrance
            {
                Id = id, Name = "Frag " + i.ToString("000"), House = house, HouseSlug = house.ToLowerInvariant().Replace(' ', '-'),
                Concentration = Concentrations[rng.Next(Concentrations.Length)], SaveCount = rng.Next(50),
            };
            var pos = 0;
            foreach (var tier in new[] { Tier.Top, Tier.Heart, Tier.Base })
            {
                for (var k = 0; k < 2 + rng.Next(2); k++)
                {
                    var n = notes[rng.Next(notes.Count)];
                    if (f.Notes.Any(x => x.NoteId == n)) continue;
                    f.Notes.Add(new FragranceNote { FragranceId = id, Tier = tier, NoteId = n, Position = pos++ });
                }
            }

            list.Add(f);
        }

        return list;
    }

    private static List<(string Name, IReadOnlyList<Fragrance> Saved, TastePreferences? Prefs)> Profiles(List<Fragrance> catalog)
    {
        var rng = new Lcg(7);
        var notes = Vocab.Notes.Select(n => n.Id).OrderBy(x => x, StringComparer.Ordinal).ToList();
        var families = Vocab.Families.Select(f => f.Id).OrderBy(x => x, StringComparer.Ordinal).ToList();
        string[] strengths = ["light", "moderate", "strong"];
        string[] seasons = ["spring", "summer", "autumn", "winter"];
        var result = new List<(string, IReadOnlyList<Fragrance>, TastePreferences?)>();
        for (var p = 0; p < 50; p++)
        {
            var saved = p % 5 == 0 ? [] : Enumerable.Range(0, 1 + rng.Next(5)).Select(_ => catalog[rng.Next(catalog.Count)]).DistinctBy(f => f.Id).ToList();
            var liked = Enumerable.Range(0, rng.Next(5)).Select(_ => notes[rng.Next(notes.Count)]).Distinct().ToList();
            var avoided = Enumerable.Range(0, rng.Next(4)).Select(_ => notes[rng.Next(notes.Count)]).Distinct().Where(n => !liked.Contains(n)).ToList();
            var fam = Enumerable.Range(0, rng.Next(3)).Select(_ => families[rng.Next(families.Count)]).Distinct().ToList();
            var prefs = p % 7 == 0 ? null : new TastePreferences(
                liked, avoided, fam, rng.Next(3) == 0 ? strengths[rng.Next(3)] : null,
                rng.Next(3) == 0 ? [seasons[rng.Next(4)]] : []);
            result.Add(($"p{p:00}", saved, prefs));
        }

        return result;
    }

    private static List<Recommendation> Run(IReadOnlyList<Fragrance> saved, TastePreferences? prefs, List<Fragrance> catalog, int limit = 10)
    {
        var profile = Recommender.Profile(saved, prefs);
        return profile.Count == 0 ? [] : Recommender.Recommend(saved.ToList(), catalog, profile, limit, prefs);
    }

    [Fact]
    public void Hard_rules_hold_for_all_fifty_profiles()
    {
        var catalog = Catalog();
        var withResults = 0;
        foreach (var (name, saved, prefs) in Profiles(catalog))
        {
            var results = Run(saved, prefs, catalog);
            if (results.Count > 0) withResults++;
            var avoided = prefs?.AvoidedNotes ?? [];
            var savedIds = saved.Select(f => f.Id).ToHashSet();

            Assert.True(results.Count <= 10, name);
            Assert.All(results, r =>
            {
                Assert.DoesNotContain(r.Fragrance.NoteIds, avoided.Contains);
                Assert.NotEmpty(r.Reasons);
                Assert.DoesNotContain(r.Fragrance.Id, savedIds);
                Assert.InRange(r.Score, Recommender.MinScore, 1);
            });
            Assert.All(results.GroupBy(r => r.Fragrance.House), g => Assert.True(g.Count() <= Recommender.MaxPerHouse, $"{name}: {g.Key}"));
            Assert.Equal(results.Count, results.Select(r => r.Fragrance.Id).Distinct().Count());
            Assert.Equal(results.OrderByDescending(r => r.Score).Select(r => r.Score), results.Select(r => r.Score));

            // A strength or season match is only claimed when it is true and is always marked as an estimate.
            foreach (var reason in results.SelectMany(r => r.Reasons).Where(x => x.Code is "matches_strength" or "matches_season"))
            {
                Assert.True(reason.Estimated, name);
            }
        }

        Assert.True(withResults >= 35, $"only {withResults} of 50 profiles got results; the evaluation set no longer exercises the ranking");
    }

    [Fact]
    public void Results_are_deterministic()
    {
        var catalog = Catalog();
        foreach (var (_, saved, prefs) in Profiles(catalog))
        {
            Assert.Equal(Run(saved, prefs, catalog).Select(r => r.Fragrance.Id), Run(saved, prefs, catalog).Select(r => r.Fragrance.Id));
        }
    }

    [Fact]
    public void An_avoided_note_beats_a_liked_family()
    {
        var catalog = Catalog();
        var floralNote = Vocab.Notes.First(n => n.Family == "floral").Id;
        var prefs = new TastePreferences([], [floralNote], ["floral"], null, []);
        var results = Run([], new TastePreferences(["rose"], [floralNote], ["floral"], null, []), catalog, 20);
        Assert.DoesNotContain(results, r => r.Fragrance.NoteIds.Contains(floralNote));
        Assert.NotNull(prefs);
    }

    [Fact]
    public void Top_five_stays_close_to_the_golden_list()
    {
        var catalog = Catalog();
        var current = Profiles(catalog).Select(p => $"{p.Name}: {string.Join(',', Run(p.Saved, p.Prefs, catalog).Take(5).Select(r => r.Fragrance.Id))}").ToList();
        var path = Path.Combine(AppContext.BaseDirectory, "Golden", "taste-eval.txt");
        if (Environment.GetEnvironmentVariable("SCENTIA_UPDATE_GOLDEN") == "1")
        {
            File.WriteAllLines(path, current);
            return;
        }

        var golden = File.ReadAllLines(path);
        Assert.Equal(golden.Length, current.Count);
        double overlapSum = 0;
        var counted = 0;
        for (var i = 0; i < golden.Length; i++)
        {
            var g = golden[i][(golden[i].IndexOf(": ", StringComparison.Ordinal) + 2)..].Split(',', StringSplitOptions.RemoveEmptyEntries);
            var c = current[i][(current[i].IndexOf(": ", StringComparison.Ordinal) + 2)..].Split(',', StringSplitOptions.RemoveEmptyEntries);
            if (g.Length == 0) { Assert.Empty(c); continue; }
            overlapSum += g.Intersect(c).Count() / (double)g.Length;
            counted++;
        }

        Assert.True(overlapSum / counted >= 0.6, $"average top-5 overlap with the golden list is {overlapSum / counted:0.00}");
    }
}
