using Microsoft.EntityFrameworkCore;
using Scentia.Catalog.Application;
using Scentia.Catalog.Domain;
using Scentia.Contracts;

namespace Scentia.Catalog.Infrastructure;

/// <summary>F7 follow-up: the review queue for feed rows we could not match exactly, shop history switches and price points for admins.</summary>
public sealed partial class CatalogOffers
{
    public async Task<IReadOnlyList<MatchRow>> ListMatchesAsync(string? status, string? sellerId, CancellationToken ct)
    {
        var query = db.MatchCandidates.AsNoTracking().AsQueryable();
        if (!string.IsNullOrEmpty(status)) query = query.Where(c => c.Status == status);
        if (!string.IsNullOrEmpty(sellerId)) query = query.Where(c => c.SellerId == sellerId);
        var rows = await query.OrderByDescending(c => c.CreatedAt).ThenBy(c => c.Id).Take(200).ToListAsync(ct);
        var options = rows.ToDictionary(r => r.Id, r => FeedMatching.FromJson(r.Candidates));
        var labels = await LabelsAsync(options.Values.SelectMany(o => o.Select(x => x.VariantId)).Distinct().ToList(), ct);
        return rows.Select(r => new MatchRow(r.Id, r.SellerId, r.FeedBrand, r.FeedName, r.SizeMl, r.Url, r.Price, r.Status,
            options[r.Id].Select(o => new MatchOptionRow(o.VariantId, labels.GetValueOrDefault(o.VariantId, o.VariantId), o.Confidence, o.Reasons)).ToList(), r.CreatedAt, r.LastSeenAt)).ToList();
    }

    public async Task<MatchOutcome> ConfirmMatchAsync(Guid id, string? variantId, Guid adminId, CancellationToken ct)
    {
        var row = await db.MatchCandidates.FirstOrDefaultAsync(c => c.Id == id, ct);
        if (row is null) return MatchOutcome.NotFound;
        if (row.Status != MatchStatus.Pending) return MatchOutcome.Conflict;
        if (string.IsNullOrEmpty(variantId) || !FeedMatching.FromJson(row.Candidates).Any(o => o.VariantId == variantId)) return MatchOutcome.Invalid;
        if (!await db.Variants.AnyAsync(v => v.Id == variantId, ct)) return MatchOutcome.Invalid;

        var now = clock.GetUtcNow();
        if (!await db.FeedMatches.AnyAsync(m => m.SellerId == row.SellerId && m.RowKey == row.RowKey, ct))
            db.FeedMatches.Add(new FeedMatch { Id = Guid.NewGuid(), SellerId = row.SellerId, RowKey = row.RowKey, VariantId = variantId, FeedBrand = row.FeedBrand, FeedName = row.FeedName, SizeMl = row.SizeMl, CreatedBy = adminId, CreatedAt = now });
        row.Status = MatchStatus.Confirmed;
        row.DecidedBy = adminId;
        row.DecidedAt = now;
        await db.SaveChangesAsync(ct);
        return MatchOutcome.Ok;
    }

    public async Task<MatchOutcome> RejectMatchAsync(Guid id, Guid adminId, CancellationToken ct)
    {
        var row = await db.MatchCandidates.FirstOrDefaultAsync(c => c.Id == id, ct);
        if (row is null) return MatchOutcome.NotFound;
        if (row.Status != MatchStatus.Pending) return MatchOutcome.Conflict;
        row.Status = MatchStatus.Rejected;
        row.DecidedBy = adminId;
        row.DecidedAt = clock.GetUtcNow();
        await db.SaveChangesAsync(ct);
        return MatchOutcome.Ok;
    }

    public async Task<MatchOutcome> ReopenMatchAsync(Guid id, CancellationToken ct)
    {
        var row = await db.MatchCandidates.FirstOrDefaultAsync(c => c.Id == id, ct);
        if (row is null) return MatchOutcome.NotFound;
        if (row.Status is not (MatchStatus.Rejected or MatchStatus.Expired)) return MatchOutcome.Conflict;
        row.Status = MatchStatus.Pending;
        row.DecidedBy = null;
        row.DecidedAt = null;
        row.LastSeenAt = clock.GetUtcNow();
        await db.SaveChangesAsync(ct);
        return MatchOutcome.Ok;
    }

    public async Task<IReadOnlyList<FeedMatchRule>> ListFeedMatchesAsync(CancellationToken ct)
    {
        var rules = await db.FeedMatches.AsNoTracking().OrderByDescending(m => m.CreatedAt).Take(500).ToListAsync(ct);
        var labels = await LabelsAsync(rules.Select(r => r.VariantId).Distinct().ToList(), ct);
        return rules.Select(r => new FeedMatchRule(r.Id, r.SellerId, r.FeedBrand, r.FeedName, r.SizeMl, r.VariantId, labels.GetValueOrDefault(r.VariantId, r.VariantId), r.CreatedAt)).ToList();
    }

    public async Task<bool> RevokeFeedMatchAsync(Guid id, CancellationToken ct)
    {
        var rule = await db.FeedMatches.FirstOrDefaultAsync(m => m.Id == id, ct);
        if (rule is null) return false;
        await db.Offers.Where(o => o.SellerId == rule.SellerId && o.VariantId == rule.VariantId && o.SizeMl == rule.SizeMl && o.Source == OfferRules.SourceFeed).ExecuteDeleteAsync(ct);
        // The row stays out of the queue until someone reopens it, so a revoked rule is not asked again on the next run.
        await db.MatchCandidates.Where(c => c.SellerId == rule.SellerId && c.RowKey == rule.RowKey)
            .ExecuteUpdateAsync(s => s.SetProperty(c => c.Status, MatchStatus.Rejected).SetProperty(c => c.DecidedAt, clock.GetUtcNow()), ct);
        db.FeedMatches.Remove(rule);
        await db.SaveChangesAsync(ct);
        return true;
    }

    public async Task<MatchOutcome> SetSellerHistoryAsync(string id, bool keep, CancellationToken ct)
    {
        var seller = await db.Sellers.FirstOrDefaultAsync(s => s.Id == id, ct);
        if (seller is null) return MatchOutcome.NotFound;
        if (keep && string.IsNullOrWhiteSpace(seller.Note)) return MatchOutcome.Invalid;
        seller.KeepHistory = keep;
        if (!keep) await db.PricePoints.Where(p => p.SellerId == id).ExecuteDeleteAsync(ct);
        await db.SaveChangesAsync(ct);
        return MatchOutcome.Ok;
    }

    public async Task<MatchOutcome> SetSellerNoteAsync(string id, string? note, CancellationToken ct)
    {
        var seller = await db.Sellers.FirstOrDefaultAsync(s => s.Id == id, ct);
        if (seller is null) return MatchOutcome.NotFound;
        var clean = note?.Trim();
        if (clean is { Length: > 300 } || clean?.Any(c => char.IsControl(c) && c is not '\n') == true) return MatchOutcome.Invalid;
        if (string.IsNullOrEmpty(clean))
        {
            // History stays off by default and may only run while a written answer is on record.
            if (seller.KeepHistory) return MatchOutcome.Conflict;
            clean = null;
        }
        seller.Note = clean;
        await db.SaveChangesAsync(ct);
        return MatchOutcome.Ok;
    }

    public async Task<IReadOnlyList<AdminPricePoint>> ListPricePointsAsync(string fragranceId, CancellationToken ct) =>
        await (from p in db.PricePoints.AsNoTracking()
               join v in db.Variants.AsNoTracking() on p.VariantId equals v.Id
               where v.FragranceId == fragranceId
               orderby p.SeenAt descending
               select new AdminPricePoint(p.Id, p.VariantId, p.SellerId, p.SizeMl, p.Price, p.SeenAt, p.Source, p.Retracted)).Take(200).ToListAsync(ct);

    public async Task<bool> RetractPricePointAsync(long id, CancellationToken ct) =>
        await db.PricePoints.Where(p => p.Id == id).ExecuteUpdateAsync(s => s.SetProperty(p => p.Retracted, true), ct) > 0;

    private async Task<Dictionary<string, string>> LabelsAsync(List<string> variantIds, CancellationToken ct)
    {
        if (variantIds.Count == 0) return [];
        var rows = await (from v in db.Variants.AsNoTracking()
                          join f in db.FragrancesV2.AsNoTracking() on v.FragranceId equals f.Id
                          join b in db.Brands.AsNoTracking() on f.BrandId equals b.Id
                          where variantIds.Contains(v.Id)
                          select new { v.Id, Brand = b.Name, f.Name, v.Concentration, v.Edition }).ToListAsync(ct);
        return rows.ToDictionary(r => r.Id, r => string.Join(' ', new[] { r.Brand, r.Name, r.Concentration, r.Edition }.Where(x => !string.IsNullOrWhiteSpace(x))));
    }
}
