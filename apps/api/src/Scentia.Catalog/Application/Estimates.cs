using Scentia.Catalog.Domain;

namespace Scentia.Catalog.Application;

public enum Intensity { Light, Moderate, Strong }

public enum Season { Spring, Summer, Autumn, Winter }

/// <summary>
/// Values we derive by a fixed, published rule (docs/GLOSSARY.md) and always show as "estimated". They are never stored and never
/// presented as facts; when the data to derive them is missing the answer is null, not a guess.
/// </summary>
public static class Estimates
{
    /// <summary>From the concentration a source gave: cologne = light, eau de toilette = moderate, eau de parfum / parfum / extrait = strong.</summary>
    public static Intensity? IntensityOf(Fragrance f)
    {
        if (string.IsNullOrWhiteSpace(f.Concentration)) return null;
        var c = TextNormalizer.Normalize(f.Concentration);
        if (c.Contains("cologne") || c == "edc") return Intensity.Light;
        if (c.Contains("toilette") || c == "edt") return Intensity.Moderate;
        if (c.Contains("parfum") || c.Contains("perfume") || c.Contains("extrait") || c == "edp") return Intensity.Strong;
        return null;
    }

    private static readonly Dictionary<string, Season[]> FamilySeasons = new()
    {
        ["citrus"] = [Season.Spring, Season.Summer],
        ["fresh"] = [Season.Spring, Season.Summer],
        ["floral"] = [Season.Spring],
        ["woody"] = [Season.Autumn],
        ["chypre"] = [Season.Autumn],
        ["fougere"] = [Season.Autumn],
        ["oriental"] = [Season.Autumn, Season.Winter],
        ["gourmand"] = [Season.Autumn, Season.Winter],
    };

    /// <summary>
    /// The seasons of the note families that make up at least 30 % of the notes (or the only family when there are three notes or fewer).
    /// Empty when the notes tell us nothing.
    /// </summary>
    public static IReadOnlySet<Season> SeasonsOf(Fragrance f, NoteVocabulary vocabulary)
    {
        var families = f.NoteIds.Select(vocabulary.FamilyOf).Where(x => x is not null).Cast<string>().ToList();
        var result = new HashSet<Season>();
        if (families.Count == 0) return result;
        var threshold = families.Count <= 3 ? 1 : (int)Math.Ceiling(families.Count * 0.3);
        foreach (var group in families.GroupBy(x => x).Where(g => g.Count() >= threshold))
        {
            if (FamilySeasons.TryGetValue(group.Key, out var seasons)) result.UnionWith(seasons);
        }

        return result;
    }

    /// <summary>The note family an accord name belongs to (accord names are free text from sources), or null.</summary>
    public static string? FamilyOfAccord(string accord)
    {
        var a = TextNormalizer.Normalize(accord);
        if (a.Contains("floral") || a.Contains("rose") || a.Contains("jasmine") || a.Contains("iris") || a.Contains("tuberose")) return "floral";
        if (a.Contains("citrus")) return "citrus";
        if (a.Contains("woody") || a.Contains("cedar") || a.Contains("sandalwood")) return "woody";
        if (a.Contains("chypre") || a.Contains("mossy") || a.Contains("patchouli")) return "chypre";
        if (a.Contains("aromatic") || a.Contains("lavender") || a.Contains("herbal") || a.Contains("fougere")) return "fougere";
        if (a.Contains("fresh") || a.Contains("aquatic") || a.Contains("marine") || a.Contains("ozonic")) return "fresh";
        if (a.Contains("sweet") || a.Contains("vanilla") || a.Contains("gourmand") || a.Contains("caramel") || a.Contains("chocolate") || a.Contains("honey") || a.Contains("coffee")) return "gourmand";
        if (a.Contains("spicy") || a.Contains("amber") || a.Contains("oud") || a.Contains("balsamic") || a.Contains("warm") || a.Contains("leather") || a.Contains("smoky")) return "oriental";
        return null;
    }

    public static IReadOnlySet<string> AccordFamilies(Fragrance f) =>
        f.Accords.Select(a => FamilyOfAccord(a.Name)).Where(x => x is not null).Cast<string>().ToHashSet();
}
