using Scentia.Library.Domain;

namespace Scentia.Library.Application;

public enum AddFavoriteResult { Added, AlreadySaved, LimitReached }

public sealed record ConsumeResult(bool Allowed, string? DenyReason, int UsedToday, int UsedThisMonth);

public sealed record UsageSnapshot(int UsedToday, int UsedThisMonth);

/// <summary>A visitor's searches in one UTC calendar month (<c>yyyy-MM</c>).</summary>
public sealed record VisitorAllowance(string Month, int Used);

/// <summary>
/// Turns a visitor's monthly count into an opaque, tamper-proof cookie value and back (implemented with Data Protection).
/// </summary>
public interface IVisitorAllowanceToken
{
    /// <summary>The count in the token, or null when it is missing, tampered with or unreadable.</summary>
    VisitorAllowance? Read(string? token);

    string Write(VisitorAllowance allowance);
}

/// <summary>Persistence port of the Library module (implemented with EF Core in Infrastructure).</summary>
public interface ILibraryStore
{
    Task<IReadOnlyList<Favorite>> ListFavoritesAsync(Guid userId, int max, CancellationToken ct);

    Task<int> CountFavoritesAsync(Guid userId, CancellationToken ct);

    /// <summary>Atomic: two parallel requests can never push a user over the limit.</summary>
    Task<AddFavoriteResult> AddFavoriteAsync(Guid userId, string fragranceId, int limit, DateTimeOffset now, CancellationToken ct);

    Task<bool> RemoveFavoriteAsync(Guid userId, string fragranceId, CancellationToken ct);

    Task AddHistoryAsync(SearchHistoryEntry entry, int keep, DateTimeOffset keepNewerThan, CancellationToken ct);

    Task<IReadOnlyList<SearchHistoryEntry>> ListHistoryAsync(Guid userId, CancellationToken ct);

    Task<bool> DeleteHistoryAsync(Guid userId, Guid id, CancellationToken ct);

    Task ClearHistoryAsync(Guid userId, CancellationToken ct);

    /// <summary>Atomic: counts one search if both limits allow it.</summary>
    Task<ConsumeResult> TryConsumeAsync(Guid userId, DateOnly today, int dailyLimit, int monthlyLimit, CancellationToken ct);

    Task RefundAsync(Guid userId, DateOnly day, CancellationToken ct);

    Task<UsageSnapshot> GetUsageAsync(Guid userId, DateOnly today, CancellationToken ct);

    Task<ConsumeResult> TryConsumeAnonymousAsync(string key, DateOnly today, int dailyLimit, CancellationToken ct);

    Task RefundAnonymousAsync(string key, DateOnly day, CancellationToken ct);

    Task<IReadOnlyList<UsageCounter>> ListUsageAsync(Guid userId, CancellationToken ct);

    Task<TasteProfile?> GetTasteAsync(Guid userId, CancellationToken ct);

    Task SaveTasteAsync(TasteProfile profile, CancellationToken ct);

    Task<bool> DeleteTasteAsync(Guid userId, CancellationToken ct);

    Task EraseUserAsync(Guid userId, CancellationToken ct);
}
