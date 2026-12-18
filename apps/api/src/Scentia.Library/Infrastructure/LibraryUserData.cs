using Scentia.Contracts;
using Scentia.Library.Application;

namespace Scentia.Library.Infrastructure;

/// <summary>Library's part of "download my data" and "delete my account".</summary>
public sealed class LibraryUserData(ILibraryStore store) : IUserDataExporter, IUserDataEraser
{
    public string Name => "library";

    public async Task<object> ExportAsync(Guid userId, CancellationToken ct)
    {
        var favorites = await store.ListFavoritesAsync(userId, int.MaxValue, ct);
        var history = await store.ListHistoryAsync(userId, ct);
        var usage = await store.ListUsageAsync(userId, ct);
        var taste = await store.GetTasteAsync(userId, ct);
        return new
        {
            tasteProfile = taste is null ? null : new { taste.LikedNotes, taste.AvoidedNotes, taste.LikedFamilies, taste.Strength, taste.Seasons, taste.QuizAnswers, taste.UpdatedAt },
            favorites = favorites.Select(f => new { f.FragranceId, f.SavedAt }),
            searchHistory = history.Select(h => new { h.CreatedAt, h.NoteIds, h.Preference, h.ResultIds }),
            dailySearchCounts = usage.Select(u => new { day = u.Day.ToString("yyyy-MM-dd"), u.Count }),
        };
    }

    public Task EraseAsync(Guid userId, CancellationToken ct) => store.EraseUserAsync(userId, ct);
}
