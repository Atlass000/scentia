namespace Scentia.Library.Application;

public sealed record TasteSuggestion(
    IReadOnlyList<string> LikedNotes, IReadOnlyList<string> AvoidedNotes, IReadOnlyList<string> LikedFamilies,
    string? Strength, IReadOnlyList<string> Seasons);

/// <summary>
/// "Easy mode": five questions with fixed answers, turned into a suggested taste profile by a fixed table (listed in docs/GLOSSARY.md).
/// No model, no free text. The result is only a suggestion; the user reviews and saves it.
/// Answers, in order: 1 occasion, 2 season, 3 scents you like (up to 3, joined with +), 4 scents you dislike (up to 3, or none), 5 strength.
/// </summary>
public static class TasteQuiz
{
    public const int MaxPicks = 3;

    /// <summary>Question 1: the occasion adds one scent family as a gentle hint (unless the user dislikes that family).</summary>
    public static readonly IReadOnlyDictionary<string, string> OccasionFamily = new Dictionary<string, string>
    {
        ["daily"] = "fresh", ["evening"] = "oriental", ["special"] = "chypre",
    };

    public static readonly string[] Seasons = ["spring", "summer", "autumn", "winter", "any"];
    public static readonly string[] Strengths = ["light", "moderate", "strong"];

    /// <summary>Scent group to the families and notes it stands for.</summary>
    public static readonly IReadOnlyDictionary<string, (string[] Families, string[] Notes)> Groups = new Dictionary<string, (string[], string[])>
    {
        ["fresh"] = (["fresh", "citrus"], ["bergamot", "aquatic", "green-tea"]),
        ["sweet"] = (["gourmand", "oriental"], ["vanilla", "tonka-bean", "caramel"]),
        ["woody"] = (["woody"], ["sandalwood", "cedarwood", "vetiver"]),
        ["floral"] = (["floral"], ["rose", "jasmine", "peony"]),
        ["spicy"] = (["oriental"], ["cardamom", "pepper", "cinnamon"]),
    };

    /// <summary>Notes that stand for a disliked group. Deliberately the strongest, most polarising ones of the group.</summary>
    public static readonly IReadOnlyDictionary<string, string[]> Dislikes = new Dictionary<string, string[]>
    {
        ["fresh"] = ["aquatic", "ozonic"],
        ["sweet"] = ["vanilla", "caramel", "tonka-bean"],
        ["woody"] = ["oud", "patchouli"],
        ["floral"] = ["tuberose", "rose"],
        ["spicy"] = ["pepper", "cinnamon"],
    };

    public static (TasteSuggestion? Suggestion, string? Error) Suggest(IReadOnlyList<string>? answers)
    {
        if (answers is not { Count: 5 }) return (null, "Five answers are needed.");
        if (!OccasionFamily.TryGetValue(answers[0], out var occasionFamily)) return (null, "Unknown answer to question 1.");
        if (!Seasons.Contains(answers[1])) return (null, "Unknown answer to question 2.");
        var likes = Picks(answers[2], false);
        if (likes is null) return (null, "Unknown answer to question 3.");
        var dislikes = Picks(answers[3], true);
        if (dislikes is null) return (null, "Unknown answer to question 4.");
        if (!Strengths.Contains(answers[4])) return (null, "Unknown answer to question 5.");

        var avoided = dislikes.SelectMany(d => Dislikes[d]).Distinct().ToList();
        // A dislike wins over a like, so a note the user said no to never appears on the liked side.
        var notes = likes.SelectMany(l => Groups[l].Notes).Distinct().Where(n => !avoided.Contains(n)).ToList();
        var families = likes.Where(l => !dislikes.Contains(l)).SelectMany(l => Groups[l].Families).Distinct().ToList();
        var dislikedFamilies = dislikes.SelectMany(d => Groups[d].Families).ToList();
        if (!families.Contains(occasionFamily) && !dislikedFamilies.Contains(occasionFamily) && families.Count < 6) families.Add(occasionFamily);
        var seasons = answers[1] == "any" ? [] : new List<string> { answers[1] };
        return (new TasteSuggestion(notes, avoided, families, answers[4], seasons), null);
    }

    private static List<string>? Picks(string answer, bool allowNone)
    {
        if (allowNone && answer == "none") return [];
        var parts = answer.Split('+', StringSplitOptions.RemoveEmptyEntries).Distinct().ToList();
        if (parts.Count is 0 or > MaxPicks) return null;
        return parts.All(Groups.ContainsKey) ? parts : null;
    }
}
