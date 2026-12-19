using Scentia.Community.Domain;

namespace Scentia.Community.Application;

public interface ICommunityStore
{
    Task<Rating?> GetRatingAsync(Guid userId, string fragranceId, CancellationToken ct);
    Task SaveRatingAsync(Guid userId, string fragranceId, int stars, DateTimeOffset now, CancellationToken ct);
    Task<bool> DeleteRatingAsync(Guid userId, string fragranceId, CancellationToken ct);
    Task<RatingTotals> GetTotalsAsync(string fragranceId, CancellationToken ct);
    Task<IReadOnlyList<Rating>> GetUserRatingsAsync(Guid userId, CancellationToken ct);
    Task EraseUserAsync(Guid userId, CancellationToken ct);
}
