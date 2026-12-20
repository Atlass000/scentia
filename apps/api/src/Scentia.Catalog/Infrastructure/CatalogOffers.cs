using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Scentia.Catalog.Application;
using Scentia.Catalog.Domain;
using Scentia.Contracts;

namespace Scentia.Catalog.Infrastructure;

/// <summary>A price as the public sees it. <c>Price</c> is null when it is too old to show; the row and its link stay.</summary>
public sealed record PublicOffer(string SellerId, string Seller, string Url, decimal? Price, string? Currency, int? SizeMl, string? Variant,
    string Freshness, DateTimeOffset CheckedAt, bool? InStock, bool Sponsored, [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] PriceHistory? History = null);

public sealed record PublicOffers(string FragranceId, IReadOnlyList<PublicOffer> Offers, bool HasSponsored);

/// <summary>Sellers and offers (F7). Admin entry now, permitted feeds later; the public read applies the freshness rules.</summary>
public sealed partial class CatalogOffers(CatalogDb db, TimeProvider clock, IConfiguration configuration) : ISellerAdmin
{
    public async Task<IReadOnlyList<SellerRow>> ListSellersAsync(CancellationToken ct)
    {
        var counts = await db.Offers.AsNoTracking().Where(o => o.SellerId != null).GroupBy(o => o.SellerId!).Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.Count, ct);
        var sellers = await db.Sellers.AsNoTracking().OrderBy(s => s.Name).ToListAsync(ct);
        return sellers.Select(s => new SellerRow(s.Id, s.Name, s.SiteUrl, s.SourceType, s.Status, s.Note, counts.GetValueOrDefault(s.Id), s.CreatedAt, s.KeepHistory)).ToList();
    }

    public async Task<SellerResult> CreateSellerAsync(SellerInput input, CancellationToken ct)
    {
        var errors = new List<string>();
        var name = input.Name?.Trim();
        if (!OfferRules.ValidName(name)) errors.Add("name");
        if (!OfferRules.ValidSiteUrl(input.SiteUrl)) errors.Add("siteUrl");
        var note = input.Note?.Trim();
        if (note is { Length: > 300 } || note?.Any(c => char.IsControl(c) && c is not '\n') == true) errors.Add("note");
        if (errors.Count > 0) return new SellerResult(null, errors);

        var id = OfferRules.Slug(name!);
        if (id.Length == 0 || await db.Sellers.AnyAsync(s => s.Id == id, ct)) return new SellerResult(null, ["name"]);
        db.Sellers.Add(new Seller { Id = id, Name = name!, SiteUrl = input.SiteUrl!, Note = string.IsNullOrEmpty(note) ? null : note, CreatedAt = clock.GetUtcNow() });
        await db.SaveChangesAsync(ct);
        return new SellerResult(id, []);
    }

    public async Task<bool> SetSellerStatusAsync(string id, string status, CancellationToken ct)
    {
        if (status is not (OfferRules.SellerActive or OfferRules.SellerPaused)) return false;
        return await db.Sellers.Where(s => s.Id == id).ExecuteUpdateAsync(s => s.SetProperty(x => x.Status, status), ct) > 0;
    }

    public async Task<FragranceOffers?> GetOffersAsync(string fragranceId, CancellationToken ct)
    {
        var variants = await db.Variants.AsNoTracking().Where(v => v.FragranceId == fragranceId).OrderBy(v => v.Id).ToListAsync(ct);
        if (variants.Count == 0 && !await db.FragrancesV2.AnyAsync(f => f.Id == fragranceId, ct)) return null;
        var ids = variants.Select(v => v.Id).ToList();
        var now = clock.GetUtcNow();
        var offers = await db.Offers.AsNoTracking().Where(o => ids.Contains(o.VariantId)).OrderBy(o => o.Seller).ThenBy(o => o.SizeMl).ToListAsync(ct);
        return new FragranceOffers(
            variants.Select(v => new AdminVariant(v.Id, v.Concentration, v.Edition)).ToList(),
            offers.Select(o => new AdminOffer(o.Id, o.VariantId, o.SellerId ?? "", o.Seller, o.Url, o.Price, o.Currency, o.SizeMl, o.Source, o.Sponsored, o.InStock, o.CheckedAt,
                OfferRules.Freshness(o.CheckedAt, now))).ToList());
    }

    public async Task<OfferResult> SaveOfferAsync(OfferInput input, CancellationToken ct)
    {
        var variant = string.IsNullOrEmpty(input.VariantId) ? null : await db.Variants.AsNoTracking().FirstOrDefaultAsync(v => v.Id == input.VariantId, ct);
        var seller = string.IsNullOrEmpty(input.SellerId) ? null : await db.Sellers.AsNoTracking().FirstOrDefaultAsync(s => s.Id == input.SellerId, ct);
        if (variant is null || seller is null) return new OfferResult(false, null, []);

        var errors = new List<string>();
        if (seller.Status != OfferRules.SellerActive) errors.Add("seller");
        if (!OfferRules.ValidPrice(input.Price)) errors.Add("price");
        if (!OfferRules.ValidSize(input.SizeMl)) errors.Add("sizeMl");
        if (!OfferRules.LinkOnSellerSite(input.Url, seller.SiteUrl)) errors.Add("url");
        if (errors.Count > 0) return new OfferResult(true, null, errors);

        var now = clock.GetUtcNow();
        var existing = await db.Offers.FirstOrDefaultAsync(o => o.VariantId == variant.Id && o.SellerId == seller.Id && o.SizeMl == input.SizeMl, ct);
        if (existing is null)
        {
            existing = new Offer { Id = Guid.NewGuid().ToString("N"), VariantId = variant.Id, SellerId = seller.Id };
            db.Offers.Add(existing);
        }

        existing.Seller = seller.Name;
        existing.Url = input.Url!;
        existing.Price = Math.Round(input.Price!.Value, 2);
        existing.Currency = OfferRules.Currency;
        existing.SizeMl = input.SizeMl;
        existing.InStock = input.InStock;
        existing.Sponsored = input.Sponsored ?? false;
        existing.Source = OfferRules.SourceAdmin;
        existing.CheckedAt = now;
        var points = new PricePointWriter(db);
        await points.LoadAsync(seller, now, variant.Id, ct);
        points.Record(variant.Id, input.SizeMl, existing.Price!.Value, now, OfferRules.SourceAdmin);
        await db.SaveChangesAsync(ct);
        return new OfferResult(true, existing.Id, []);
    }

    public async Task<IReadOnlyList<FeedRow2>> ListFeedsAsync(CancellationToken ct)
    {
        var feeds = await db.Feeds.AsNoTracking().OrderBy(f => f.SellerId).ToListAsync(ct);
        var runs = await db.FeedRuns.AsNoTracking().OrderByDescending(r => r.At).Take(200).ToListAsync(ct);
        return feeds.Select(f => new FeedRow2(f.Id, f.SellerId, f.Url, f.Enabled, f.LastRunAt, f.LastStatus,
            runs.Where(r => r.FeedId == f.Id).Take(5).Select(r => new FeedRunRow(r.At, r.Status, r.Rows, r.Updated, r.Unmatched, r.Rejected, r.Held, r.Removed, r.MatchedByName, r.Queued)).ToList())).ToList();
    }

    public async Task<SellerResult> SaveFeedAsync(string sellerId, string? url, bool enabled, CancellationToken ct)
    {
        var seller = await db.Sellers.AsNoTracking().FirstOrDefaultAsync(s => s.Id == sellerId, ct);
        if (seller is null) return new SellerResult(null, []);
        if (!OfferRules.LinkOnSellerSite(url, seller.SiteUrl)) return new SellerResult(null, ["url"]);
        var feed = await db.Feeds.FirstOrDefaultAsync(f => f.SellerId == sellerId, ct);
        if (feed is null) db.Feeds.Add(feed = new Feed { Id = sellerId, SellerId = sellerId });
        feed.Url = url!;
        feed.Enabled = enabled;
        await db.SaveChangesAsync(ct);
        return new SellerResult(feed.Id, []);
    }

    public async Task<bool> RemoveOfferAsync(string offerId, CancellationToken ct) =>
        await db.Offers.Where(o => o.Id == offerId).ExecuteDeleteAsync(ct) > 0;

    /// <summary>
    /// What a visitor sees: only offers of active sellers, for a published fragrance. Prices older than 72 hours are hidden, the link stays.
    /// Order: confirmed prices first, lowest first, then fresher, then by seller name; commission never matters.
    /// </summary>
    public async Task<PublicOffers?> GetPublicAsync(string fragranceId, CancellationToken ct)
    {
        var published = await db.FragrancesV2.AsNoTracking().AnyAsync(f => f.Id == fragranceId && f.Status == RecordStatus.Published, ct);
        if (!published) return null;
        var now = clock.GetUtcNow();
        var rows = await (from o in db.Offers.AsNoTracking()
                          join v in db.Variants.AsNoTracking() on o.VariantId equals v.Id
                          join s in db.Sellers.AsNoTracking() on o.SellerId equals s.Id
                          where v.FragranceId == fragranceId && s.Status == OfferRules.SellerActive
                          select new { Offer = o, v.Concentration, v.Edition, s.KeepHistory }).ToListAsync(ct);
        var showHistory = configuration.GetValue("Prices:HistoryEnabled", false);
        var points = showHistory && rows.Any(r => r.KeepHistory)
            ? (await db.PricePoints.AsNoTracking().Where(p => !p.Retracted && p.Price > 0 && rows.Select(r => r.Offer.VariantId).Contains(p.VariantId)).ToListAsync(ct))
                .ToLookup(p => (p.SellerId, p.VariantId, p.SizeMl))
            : null;
        var offers = rows.Select(r =>
            {
                var o = r.Offer;
                var freshness = OfferRules.Freshness(o.CheckedAt, now);
                var shown = freshness != OfferRules.Hidden;
                var label = string.Join(' ', new[] { r.Concentration, r.Edition }.Where(x => !string.IsNullOrWhiteSpace(x)));
                return new PublicOffer(o.SellerId!, o.Seller, o.Url, shown ? o.Price : null, shown ? o.Currency : null, o.SizeMl,
                    label.Length == 0 ? null : label, freshness, o.CheckedAt, shown ? o.InStock : null, o.Sponsored,
                    shown && points is not null && r.KeepHistory ? PriceHistoryRules.Compute(points[(o.SellerId!, o.VariantId, o.SizeMl ?? 0)], now) : null);
            })
            .OrderBy(o => o.Price is null).ThenBy(o => o.Price).ThenByDescending(o => o.CheckedAt).ThenBy(o => o.Seller, StringComparer.Ordinal).ToList();
        return new PublicOffers(fragranceId, offers, offers.Any(o => o.Sponsored));
    }
}
