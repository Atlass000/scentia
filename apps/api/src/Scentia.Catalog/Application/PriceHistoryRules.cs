using Scentia.Catalog.Domain;

namespace Scentia.Catalog.Application;

/// <summary>Lowest and highest price among the points we saw in the last <c>Days</c> days, and when we first saw each.</summary>
public sealed record HistoryWindow(int Days, decimal Min, DateTimeOffset MinSince, decimal Max, DateTimeOffset MaxSince, int Points);

/// <summary>What a visitor may see about the past of one price. <c>Building</c> means: not enough data yet, say so and show nothing else.</summary>
public sealed record PriceHistory(bool Building, IReadOnlyList<HistoryWindow> Windows);

/// <summary>
/// F7 display rules for price history. Enough data means at least 3 points in the window and the first point at least 14 days old.
/// The price that was in effect when the window began counts as a point we saw. Retracted points are ignored. Pure, so tests use a fake clock.
/// </summary>
public static class PriceHistoryRules
{
    public const int MinPoints = 3;
    public const int MinAgeDays = 14;
    public const int MaxPointsPerDay = 4;
    public static readonly int[] WindowDays = [30, 90];

    public static PriceHistory Compute(IEnumerable<OfferPricePoint> points, DateTimeOffset now)
    {
        var all = points.Where(p => !p.Retracted && p.SeenAt <= now).OrderBy(p => p.SeenAt).ToList();
        if (all.Count == 0 || now - all[0].SeenAt < TimeSpan.FromDays(MinAgeDays)) return new PriceHistory(true, []);

        var windows = new List<HistoryWindow>();
        foreach (var days in WindowDays)
        {
            var start = now.AddDays(-days);
            var seen = all.Where(p => p.SeenAt >= start).ToList();
            var before = all.LastOrDefault(p => p.SeenAt < start);
            if (before is not null) seen.Insert(0, before);
            if (seen.Count < MinPoints) continue;
            var min = seen.Min(p => p.Price);
            var max = seen.Max(p => p.Price);
            windows.Add(new HistoryWindow(days, min, Since(seen, min, start), max, Since(seen, max, start), seen.Count));
        }

        return windows.Count == 0 ? new PriceHistory(true, []) : new PriceHistory(false, windows);
    }

    /// <summary>The first time within the window that this price was in effect.</summary>
    private static DateTimeOffset Since(List<OfferPricePoint> seen, decimal price, DateTimeOffset start)
    {
        var at = seen.First(p => p.Price == price).SeenAt;
        return at < start ? start : at;
    }
}
