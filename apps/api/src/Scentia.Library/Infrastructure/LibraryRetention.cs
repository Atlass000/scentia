using Microsoft.EntityFrameworkCore;
using Scentia.Contracts;

namespace Scentia.Library.Infrastructure;

/// <summary>Library's scheduled cleanup (docs/DATA_PRIVACY.md): search history 12 months, anonymous keys 2 days, daily counters about 2 months.</summary>
public sealed class LibraryRetention(LibraryDb db) : IRetentionTask
{
    public const int HistoryMonths = 12;
    public const int CounterDays = 62;

    public string Name => "library";

    public async Task<int> RunAsync(DateTimeOffset now, CancellationToken cancellationToken)
    {
        var today = DateOnly.FromDateTime(now.UtcDateTime);
        var history = await db.SearchHistory.Where(h => h.CreatedAt < now.AddMonths(-HistoryMonths)).ExecuteDeleteAsync(cancellationToken);
        var anonymous = await db.AnonymousUsage.Where(a => a.Day < today.AddDays(-1)).ExecuteDeleteAsync(cancellationToken);
        var counters = await db.UsageCounters.Where(c => c.Day < today.AddDays(-CounterDays)).ExecuteDeleteAsync(cancellationToken);
        return history + anonymous + counters;
    }
}
