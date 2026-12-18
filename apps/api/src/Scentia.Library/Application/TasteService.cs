using Microsoft.Extensions.Options;
using Scentia.Contracts;
using Scentia.Library.Domain;

namespace Scentia.Library.Application;

public sealed record TasteInput(
    IReadOnlyList<string>? LikedNotes, IReadOnlyList<string>? AvoidedNotes, IReadOnlyList<string>? LikedFamilies,
    string? Strength, IReadOnlyList<string>? Seasons, IReadOnlyList<string>? QuizAnswers);

public sealed record TasteView(
    IReadOnlyList<string> LikedNotes, IReadOnlyList<string> AvoidedNotes, IReadOnlyList<string> LikedFamilies,
    string? Strength, IReadOnlyList<string> Seasons, IReadOnlyList<string> QuizAnswers, DateTimeOffset UpdatedAt);

public sealed record TasteState(TasteView? Profile, bool CanSave);

public enum SaveTasteOutcome { Saved, PlanRequired, Invalid }

/// <summary>The stored taste profile (F4). Ids only, validated against our vocabulary; saving needs a paid plan.</summary>
public sealed class TasteService(ILibraryStore store, IUserPlan plans, INoteVocabulary vocabulary, IOptions<LibraryOptions> options, TimeProvider clock)
{
    public const int MaxNotes = 20;
    public const int MaxFamilies = 6;
    public const int MaxSeasons = 4;
    public const int QuizQuestions = 5;
    private static readonly string[] Strengths = ["light", "moderate", "strong"];
    private static readonly string[] SeasonIds = ["spring", "summer", "autumn", "winter"];

    public async Task<bool> CanSaveAsync(Guid userId, CancellationToken ct)
    {
        var code = (await plans.GetAsync(userId, ct)).Code;
        return options.Value.TasteProfilePlans.Any(p => string.Equals(p, code, StringComparison.OrdinalIgnoreCase));
    }

    public async Task<TasteState> GetAsync(Guid userId, CancellationToken ct)
    {
        var canSave = await CanSaveAsync(userId, ct);
        var t = await store.GetTasteAsync(userId, ct);
        return new TasteState(t is null ? null : ToView(t), canSave);
    }

    public async Task<(SaveTasteOutcome Outcome, IReadOnlyList<string> Errors)> SaveAsync(Guid userId, TasteInput input, CancellationToken ct)
    {
        if (!await CanSaveAsync(userId, ct)) return (SaveTasteOutcome.PlanRequired, []);
        var errors = new List<string>();
        var liked = Distinct(input.LikedNotes, "likedNotes", MaxNotes, vocabulary.IsNote, errors);
        var avoided = Distinct(input.AvoidedNotes, "avoidedNotes", MaxNotes, vocabulary.IsNote, errors);
        var families = Distinct(input.LikedFamilies, "likedFamilies", MaxFamilies, vocabulary.IsFamily, errors);
        var seasons = Distinct(input.Seasons, "seasons", MaxSeasons, s => SeasonIds.Contains(s), errors);
        var quiz = (input.QuizAnswers ?? []).ToList();
        if (quiz.Count != 0 && quiz.Count != QuizQuestions) errors.Add($"quizAnswers needs {QuizQuestions} answers or none.");
        if (quiz.Any(a => a.Length is 0 or > 40 || !a.All(c => c is (>= 'a' and <= 'z') or (>= '0' and <= '9') or '-' or '_' or '+'))) errors.Add("quizAnswers has an invalid option id.");
        if (liked.Intersect(avoided).Any()) errors.Add("A note cannot be both liked and avoided.");
        var strength = string.IsNullOrWhiteSpace(input.Strength) ? null : input.Strength.Trim();
        if (strength is not null && !Strengths.Any(x => x == strength)) errors.Add("strength must be light, moderate or strong.");
        if (errors.Count > 0) return (SaveTasteOutcome.Invalid, errors);

        await store.SaveTasteAsync(new TasteProfile
        {
            UserId = userId, LikedNotes = liked, AvoidedNotes = avoided, LikedFamilies = families, Strength = strength,
            Seasons = seasons, QuizAnswers = quiz, UpdatedAt = clock.GetUtcNow(),
        }, ct);
        return (SaveTasteOutcome.Saved, []);
    }

    public Task<bool> DeleteAsync(Guid userId, CancellationToken ct) => store.DeleteTasteAsync(userId, ct);

    private static List<string> Distinct(IReadOnlyList<string>? values, string field, int max, Func<string, bool> valid, List<string> errors)
    {
        var list = (values ?? []).Select(v => v?.Trim() ?? "").Distinct(StringComparer.Ordinal).ToList();
        if (list.Count > max) errors.Add($"{field} has at most {max} entries.");
        if (list.Any(v => !valid(v))) errors.Add($"{field} has an unknown id.");
        return list;
    }

    private static TasteView ToView(TasteProfile t) => new(t.LikedNotes, t.AvoidedNotes, t.LikedFamilies, t.Strength, t.Seasons, t.QuizAnswers, t.UpdatedAt);
}
