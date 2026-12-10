using Microsoft.Extensions.Options;
using Scentia.Contracts;
using Scentia.Library.Domain;

namespace Scentia.Library.Application;

public sealed record FavoriteView(string FragranceId, string Name, string House, DateTimeOffset SavedAt);

public sealed record HistoryResultView(string Id, string Name, string House);

public sealed record HistoryView(Guid Id, IReadOnlyList<string> NoteIds, string Preference, DateTimeOffset CreatedAt, IReadOnlyList<HistoryResultView> Results);

public sealed record UsageView(string Plan, int DailyLimit, int UsedToday, int MonthlyLimit, int UsedThisMonth, int FavoritesLimit, int FavoritesCount);

public enum SaveFavoriteOutcome { Saved, AlreadySaved, NotFound, LimitReached }

/// <summary>Favorites, history and usage of one signed-in user. Every method takes the user id from the session, never from the request.</summary>
public sealed class LibraryService(ILibraryStore store, IFragranceLookup catalog, IUserPlan plans, IOptions<LibraryOptions> options, TimeProvider clock)
{
    public async Task<(IReadOnlyList<FavoriteView> Items, int Limit)> ListFavoritesAsync(Guid userId, CancellationToken ct)
    {
        var plan = await plans.GetAsync(userId, ct);
        var rows = await store.ListFavoritesAsync(userId, options.Value.ListFavoritesMax, ct);
        var known = await catalog.GetSummariesAsync(rows.Select(r => r.FragranceId).ToList(), ct);
        // A fragrance that was hidden or removed since it was saved simply disappears from the list.
        var items = rows.Where(r => known.ContainsKey(r.FragranceId))
            .Select(r => new FavoriteView(r.FragranceId, known[r.FragranceId].Name, known[r.FragranceId].House, r.SavedAt))
            .ToList();
        return (items, plan.Favorites);
    }

    public async Task<SaveFavoriteOutcome> SaveFavoriteAsync(Guid userId, string fragranceId, CancellationToken ct)
    {
        var known = await catalog.GetSummariesAsync([fragranceId], ct);
        if (!known.ContainsKey(fragranceId)) return SaveFavoriteOutcome.NotFound;
        var plan = await plans.GetAsync(userId, ct);
        return await store.AddFavoriteAsync(userId, fragranceId, plan.Favorites, clock.GetUtcNow(), ct) switch
        {
            AddFavoriteResult.Added => SaveFavoriteOutcome.Saved,
            AddFavoriteResult.AlreadySaved => SaveFavoriteOutcome.AlreadySaved,
            _ => SaveFavoriteOutcome.LimitReached,
        };
    }

    public Task<bool> RemoveFavoriteAsync(Guid userId, string fragranceId, CancellationToken ct) =>
        store.RemoveFavoriteAsync(userId, fragranceId, ct);

    public async Task<IReadOnlyList<HistoryView>> ListHistoryAsync(Guid userId, CancellationToken ct)
    {
        var rows = await store.ListHistoryAsync(userId, ct);
        var known = await catalog.GetSummariesAsync(rows.SelectMany(r => r.ResultIds).Distinct().ToList(), ct);
        return rows.Select(r => new HistoryView(
            r.Id, r.NoteIds, r.Preference, r.CreatedAt,
            r.ResultIds.Where(known.ContainsKey).Select(id => new HistoryResultView(id, known[id].Name, known[id].House)).ToList())).ToList();
    }

    public Task<bool> DeleteHistoryAsync(Guid userId, Guid id, CancellationToken ct) => store.DeleteHistoryAsync(userId, id, ct);

    public Task ClearHistoryAsync(Guid userId, CancellationToken ct) => store.ClearHistoryAsync(userId, ct);

    public async Task<UsageView> GetUsageAsync(Guid userId, CancellationToken ct)
    {
        var plan = await plans.GetAsync(userId, ct);
        var today = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
        var usage = await store.GetUsageAsync(userId, today, ct);
        var favorites = await store.CountFavoritesAsync(userId, ct);
        return new UsageView(plan.Code, plan.DailySearches, usage.UsedToday, plan.MonthlySearches, usage.UsedThisMonth, plan.Favorites, favorites);
    }
}
