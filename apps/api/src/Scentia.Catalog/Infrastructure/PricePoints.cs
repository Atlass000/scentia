using Microsoft.EntityFrameworkCore;
using Scentia.Catalog.Application;
using Scentia.Catalog.Domain;
using Scentia.Contracts;

namespace Scentia.Catalog.Infrastructure;

/// <summary>
/// Writes price points for one shop (F7 history). A point is added only when the accepted price changed, at most 4 per offer and day
/// (later changes that day replace the day's last point). Call <see cref="LoadAsync"/> once, then <see cref="Record"/> per row, then save.
/// Does nothing when the shop did not allow history.
/// </summary>
public sealed class PricePointWriter(CatalogDb db)
{
    private readonly Dictionary<(string Variant, int Size), OfferPricePoint> latest = [];
    private readonly Dictionary<(string Variant, int Size), List<OfferPricePoint>> today = [];
    private string sellerId = "";
    private bool enabled;

    public async Task LoadAsync(Seller seller, DateTimeOffset now, string? variantId, CancellationToken ct)
    {
        sellerId = seller.Id;
        enabled = seller.KeepHistory;
        if (!enabled) return;
        var points = db.PricePoints.Where(p => p.SellerId == seller.Id);
        if (variantId is not null) points = points.Where(p => p.VariantId == variantId);
        var newest = await points.Where(p => !p.Retracted
            && !db.PricePoints.Any(q => q.SellerId == p.SellerId && q.VariantId == p.VariantId && q.SizeMl == p.SizeMl && !q.Retracted && q.SeenAt > p.SeenAt)).ToListAsync(ct);
        foreach (var p in newest) latest[(p.VariantId, p.SizeMl)] = p;
        var dayStart = new DateTimeOffset(now.UtcDateTime.Date, TimeSpan.Zero);
        foreach (var p in await points.Where(p => p.SeenAt >= dayStart).ToListAsync(ct))
        {
            if (!today.TryGetValue((p.VariantId, p.SizeMl), out var list)) today[(p.VariantId, p.SizeMl)] = list = [];
            list.Add(p);
        }
    }

    /// <summary>Records an accepted price. Returns true when a point was added or replaced.</summary>
    public bool Record(string variantId, int? sizeMl, decimal price, DateTimeOffset now, string source)
    {
        if (!enabled || !OfferRules.ValidPrice(price)) return false;
        var key = (variantId, sizeMl ?? 0);
        price = Math.Round(price, 2);
        if (latest.TryGetValue(key, out var last) && last.Price == price) return false;

        if (!today.TryGetValue(key, out var list)) today[key] = list = [];
        if (list.Count >= PriceHistoryRules.MaxPointsPerDay)
        {
            var lastOfDay = list.OrderBy(p => p.SeenAt).Last();
            lastOfDay.Price = price;
            lastOfDay.SeenAt = now;
            latest[key] = lastOfDay;
            return true;
        }

        var point = new OfferPricePoint { VariantId = variantId, SellerId = sellerId, SizeMl = key.Item2, Price = price, SeenAt = now, Source = source };
        db.PricePoints.Add(point);
        list.Add(point);
        latest[key] = point;
        return true;
    }
}

/// <summary>
/// Daily cleanup of F7 data (docs/DATA_PRIVACY.md): price points older than 180 days go, except the newest one per offer older than that
/// (so a price that has not changed still has its starting point); review rows of shop lines we have not seen for 30 days expire and are deleted after 90 more.
/// </summary>
public sealed class CatalogRetention(CatalogDb db) : IRetentionTask
{
    public const int PointDays = 180;

    public string Name => "catalog";

    public async Task<int> RunAsync(DateTimeOffset now, CancellationToken cancellationToken)
    {
        var touched = 0;
        var cutoff = now.AddDays(-PointDays);
        var old = await db.PricePoints.AsNoTracking().Where(p => p.SeenAt < cutoff).Select(p => new { p.Id, p.SellerId, p.VariantId, p.SizeMl, p.SeenAt }).ToListAsync(cancellationToken);
        var drop = old.GroupBy(p => (p.SellerId, p.VariantId, p.SizeMl))
            .SelectMany(g => g.OrderByDescending(p => p.SeenAt).ThenByDescending(p => p.Id).Skip(1)).Select(p => p.Id).ToList();
        foreach (var batch in drop.Chunk(1000))
            touched += await db.PricePoints.Where(p => batch.Contains(p.Id)).ExecuteDeleteAsync(cancellationToken);

        var expireBefore = now.AddDays(-FeedMatching.ExpireAfterDays);
        touched += await db.MatchCandidates.Where(c => (c.Status == MatchStatus.Pending || c.Status == MatchStatus.Rejected) && c.LastSeenAt < expireBefore)
            .ExecuteUpdateAsync(s => s.SetProperty(c => c.Status, MatchStatus.Expired), cancellationToken);
        var deleteBefore = now.AddDays(-(FeedMatching.ExpireAfterDays + FeedMatching.DeleteExpiredAfterDays));
        touched += await db.MatchCandidates.Where(c => c.Status == MatchStatus.Expired && c.LastSeenAt < deleteBefore).ExecuteDeleteAsync(cancellationToken);
        return touched;
    }
}
