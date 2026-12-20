using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Scentia.Catalog.Application;
using Scentia.Catalog.Domain;

namespace Scentia.Catalog.Infrastructure;

/// <summary>
/// Applies the rows of one successful feed run (F7). Every row is checked before it touches an offer: a price outside the sane range,
/// a link that is not on the shop's own site, or a variant we cannot match is counted and skipped. A price that jumps by more than
/// 60 percent is held (the old price stays and keeps ageing). Offers this feed no longer lists are removed at once.
/// A failed run never reaches this class, so it can never refresh a check time.
/// </summary>
public sealed class FeedImporter(CatalogDb db, TimeProvider clock)
{
    public const decimal JumpLimit = 0.6m;
    public const int MaxRows = 5000;

    public async Task<FeedRun> ApplyAsync(Feed feed, Seller seller, IReadOnlyList<FeedRow> rows, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var run = new FeedRun { Id = Guid.NewGuid(), FeedId = feed.Id, At = now, Status = "ok", Rows = Math.Min(rows.Count, MaxRows) };
        var variants = await db.Variants.AsNoTracking().Select(v => new { v.Id, v.Gtin }).ToListAsync(ct);
        var byId = variants.ToDictionary(v => v.Id);
        var byGtin = variants.Where(v => !string.IsNullOrEmpty(v.Gtin)).GroupBy(v => v.Gtin!).Where(g => g.Count() == 1).ToDictionary(g => g.Key, g => g.Single().Id);
        var existing = await db.Offers.Where(o => o.SellerId == seller.Id && o.Source == OfferRules.SourceFeed).ToListAsync(ct);
        var kept = new HashSet<string>();
        var points = new PricePointWriter(db);
        await points.LoadAsync(seller, now, null, ct);
        var names = new NameMatcher(db, seller, now);

        foreach (var row in rows.Take(MaxRows))
        {
            var variantId = row.VariantId is { } v && byId.ContainsKey(v) ? v : row.Gtin is { } g && byGtin.TryGetValue(g, out var found) ? found : null;
            var valid = OfferRules.ValidPrice(row.Price) && OfferRules.ValidSize(row.SizeMl) && OfferRules.LinkOnSellerSite(row.Url, seller.SiteUrl);
            if (variantId is null)
            {
                var byName = await names.TryAsync(row, valid, byId.ContainsKey, ct);
                if (byName.VariantId is null)
                {
                    if (byName.Queued) run.Queued++;
                    else if (byName.Rejected) run.Rejected++;
                    else run.Unmatched++;
                    continue;
                }

                variantId = byName.VariantId;
                run.MatchedByName++;
            }

            if (!valid) { run.Rejected++; continue; }

            var offer = existing.FirstOrDefault(o => o.VariantId == variantId && o.SizeMl == row.SizeMl);
            if (offer is not null)
            {
                kept.Add(offer.Id);
                if (offer.Price is { } old && old > 0 && Math.Abs(row.Price!.Value - old) / old > JumpLimit) { run.Held++; continue; }
            }
            else
            {
                offer = new Offer { Id = Guid.NewGuid().ToString("N"), VariantId = variantId, SellerId = seller.Id, Source = OfferRules.SourceFeed };
                db.Offers.Add(offer);
                existing.Add(offer);
                kept.Add(offer.Id);
            }

            offer.Seller = seller.Name;
            offer.Url = row.Url!;
            offer.Price = Math.Round(row.Price!.Value, 2);
            offer.Currency = OfferRules.Currency;
            offer.SizeMl = row.SizeMl;
            offer.InStock = row.InStock;
            offer.Sponsored = seller.SourceType == OfferRules.SourceAffiliate;
            offer.CheckedAt = now;
            points.Record(variantId, row.SizeMl, offer.Price.Value, now, offer.Sponsored ? OfferRules.SourceAffiliate : OfferRules.SourceFeed);
            run.Updated++;
        }

        var gone = existing.Where(o => !kept.Contains(o.Id)).ToList();
        db.Offers.RemoveRange(gone);
        run.Removed = gone.Count;
        db.FeedRuns.Add(run);
        feed.LastRunAt = now;
        feed.LastStatus = "ok";
        db.Feeds.Update(feed);
        await db.SaveChangesAsync(ct);
        return run;
    }
}

/// <summary>Result of looking for a variant by brand and name: linked, put in the review queue, rejected (bad row), or left alone.</summary>
internal readonly record struct NameMatch(string? VariantId, bool Queued, bool Rejected);

/// <summary>
/// Name matching for one feed run. Order: a rule an admin confirmed, then exactly one variant with the same normalised brand, name and concentration
/// (a size must be given), then a human queue of close candidates of the same brand. A row someone rejected stays out of the queue until its text changes.
/// </summary>
internal sealed class NameMatcher(CatalogDb db, Seller seller, DateTimeOffset now)
{
    private Dictionary<string, string>? rules;
    private Dictionary<string, MatchCandidate>? queue;
    private List<MatchTarget>? targets;
    private int pending;

    public async Task<NameMatch> TryAsync(FeedRow row, bool valid, Func<string, bool> variantExists, CancellationToken ct)
    {
        var brand = FeedMatching.CleanText(row.Brand);
        var name = FeedMatching.CleanText(row.Name);
        if (brand is null || name is null || row.SizeMl is not > 0) return default;

        rules ??= await db.FeedMatches.AsNoTracking().Where(m => m.SellerId == seller.Id).ToDictionaryAsync(m => m.RowKey, m => m.VariantId, ct);
        var brandKey = FeedMatching.Key(brand);
        var nameKey = FeedMatching.NameWithoutBrand(brandKey, FeedMatching.Key(name));
        if (brandKey.Length == 0 || nameKey.Length == 0) return default;
        var key = FeedMatching.RowKey(seller.Id, brandKey, nameKey, row.SizeMl);
        if (rules.TryGetValue(key, out var ruleVariant) && variantExists(ruleVariant)) return new NameMatch(ruleVariant, false, false);

        targets ??= await LoadTargetsAsync(ct);
        var sameBrand = targets.Where(t => t.BrandKey == brandKey).ToList();
        if (sameBrand.Count == 0) return default;
        var (exact, _) = FeedMatching.Exact(brandKey, nameKey, sameBrand);
        if (exact is not null) return new NameMatch(exact, false, false);

        var options = FeedMatching.Candidates(brandKey, nameKey, sameBrand);
        if (options.Count == 0) return default;
        if (!valid) return new NameMatch(null, false, true);

        queue ??= await db.MatchCandidates.Where(c => c.SellerId == seller.Id).ToDictionaryAsync(c => c.RowKey, ct);
        if (pending == 0) pending = queue.Values.Count(c => c.Status == MatchStatus.Pending);
        if (queue.TryGetValue(key, out var known))
        {
            known.LastSeenAt = now;
            if (known.Status == MatchStatus.Pending) { Fill(known, row, options); return default; }
            if (known.Status != MatchStatus.Expired || pending >= FeedMatching.PendingCap) return default;
            known.Status = MatchStatus.Pending;
            known.DecidedBy = null;
            known.DecidedAt = null;
            Fill(known, row, options);
            pending++;
            return new NameMatch(null, true, false);
        }

        if (pending >= FeedMatching.PendingCap) return default;
        var created = new MatchCandidate { Id = Guid.NewGuid(), SellerId = seller.Id, RowKey = key, FeedBrand = brand, FeedName = name, CreatedAt = now, LastSeenAt = now };
        Fill(created, row, options);
        db.MatchCandidates.Add(created);
        queue[key] = created;
        pending++;
        return new NameMatch(null, true, false);
    }

    private static void Fill(MatchCandidate c, FeedRow row, IReadOnlyList<MatchOption> options)
    {
        c.SizeMl = row.SizeMl;
        c.Url = row.Url!;
        c.Price = row.Price is { } p ? Math.Round(p, 2) : null;
        c.Candidates = FeedMatching.ToJson(options);
    }

    private async Task<List<MatchTarget>> LoadTargetsAsync(CancellationToken ct)
    {
        var rows = await (from v in db.Variants.AsNoTracking()
                          join f in db.FragrancesV2.AsNoTracking() on v.FragranceId equals f.Id
                          join b in db.Brands.AsNoTracking() on f.BrandId equals b.Id
                          where f.Status == RecordStatus.Published
                          select new { v.Id, v.FragranceId, v.Concentration, v.Edition, FragranceName = f.Name, BrandName = b.Name }).ToListAsync(ct);
        var counts = rows.GroupBy(r => r.FragranceId).ToDictionary(g => g.Key, g => g.Count());
        return rows.Select(r => FeedMatching.Target(r.Id, r.FragranceId, r.BrandName, r.FragranceName, r.Concentration, r.Edition, counts[r.FragranceId])).ToList();
    }
}

/// <summary>Reads a feed over https: the address was checked against the shop's site, redirects are not followed, the answer is capped.</summary>
public sealed class FeedFetcher(HttpClient http)
{
    public const int MaxBytes = 1_048_576;

    public async Task<IReadOnlyList<FeedRow>> FetchAsync(Feed feed, Seller seller, CancellationToken ct)
    {
        if (!OfferRules.LinkOnSellerSite(feed.Url, seller.SiteUrl)) throw new InvalidOperationException("The feed address is not on the shop's own site.");
        using var response = await http.GetAsync(feed.Url, HttpCompletionOption.ResponseHeadersRead, ct);
        if (response.StatusCode is >= HttpStatusCode.MultipleChoices and < HttpStatusCode.BadRequest) throw new InvalidOperationException("The feed redirected; redirects are not followed.");
        response.EnsureSuccessStatusCode();
        await using var stream = await response.Content.ReadAsStreamAsync(ct);
        using var buffer = new MemoryStream();
        var chunk = new byte[16 * 1024];
        int read;
        while ((read = await stream.ReadAsync(chunk, ct)) > 0)
        {
            buffer.Write(chunk, 0, read);
            if (buffer.Length > MaxBytes) throw new InvalidOperationException("The feed is larger than 1 MB.");
        }

        return Parse(buffer.ToArray());
    }

    /// <summary>Expected shape: <c>{"offers":[{"variantId"|"gtin"|("brand","name"), "price", "sizeMl", "url", "inStock"}]}</c>. Anything else is an error, never a guess.</summary>
    public static IReadOnlyList<FeedRow> Parse(byte[] json)
    {
        using var doc = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 8 });
        if (doc.RootElement.ValueKind != JsonValueKind.Object || !doc.RootElement.TryGetProperty("offers", out var list) || list.ValueKind != JsonValueKind.Array)
            throw new InvalidOperationException("The feed has no offers list.");
        var rows = new List<FeedRow>();
        foreach (var e in list.EnumerateArray().Take(FeedImporter.MaxRows + 1))
        {
            if (e.ValueKind != JsonValueKind.Object) continue;
            string? Text(string name) => e.TryGetProperty(name, out var p) && p.ValueKind == JsonValueKind.String ? p.GetString() : null;
            decimal? price = e.TryGetProperty("price", out var pr) && pr.ValueKind == JsonValueKind.Number && pr.TryGetDecimal(out var d) ? d : null;
            int? size = e.TryGetProperty("sizeMl", out var sz) && sz.ValueKind == JsonValueKind.Number && sz.TryGetInt32(out var s) ? s : null;
            bool? stock = e.TryGetProperty("inStock", out var st) && st.ValueKind is JsonValueKind.True or JsonValueKind.False ? st.GetBoolean() : null;
            rows.Add(new FeedRow(Text("variantId"), Text("gtin"), price, size, Text("url"), stock, Text("brand"), Text("name")));
        }

        return rows;
    }
}

/// <summary>Runs every enabled feed of an active shop about once an hour. One failing feed never stops the others; a failure keeps the old prices ageing.</summary>
public sealed class FeedRunner(IServiceScopeFactory scopes, Microsoft.Extensions.Configuration.IConfiguration configuration, TimeProvider clock, ILogger<FeedRunner> log) : Microsoft.Extensions.Hosting.BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!configuration.GetValue("Feeds:Enabled", true)) return;
        try
        {
            await Task.Delay(TimeSpan.FromMinutes(10), clock, stoppingToken);
            using var timer = new PeriodicTimer(TimeSpan.FromHours(1), clock);
            do { await RunOnceAsync(stoppingToken); }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException)
        {
            // shutting down
        }
    }

    public async Task RunOnceAsync(CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<CatalogDb>();
        var fetcher = scope.ServiceProvider.GetRequiredService<FeedFetcher>();
        var importer = scope.ServiceProvider.GetRequiredService<FeedImporter>();
        var feeds = await db.Feeds.Where(f => f.Enabled).ToListAsync(ct);
        foreach (var feed in feeds)
        {
            try
            {
                var seller = await db.Sellers.AsNoTracking().FirstOrDefaultAsync(s => s.Id == feed.SellerId && s.Status == OfferRules.SellerActive, ct);
                if (seller is null) continue;
                var run = await importer.ApplyAsync(feed, seller, await fetcher.FetchAsync(feed, seller, ct), ct);
                log.LogInformation("Feed {Feed}: {Rows} rows, {Updated} updated, {Unmatched} unmatched, {Rejected} rejected, {Held} held, {Removed} removed", feed.Id, run.Rows, run.Updated, run.Unmatched, run.Rejected, run.Held, run.Removed);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // The old prices stay and keep ageing; their check time is not refreshed.
                feed.LastRunAt = clock.GetUtcNow();
                feed.LastStatus = "failed";
                await db.SaveChangesAsync(ct);
                log.LogWarning("Feed {Feed} failed: {Reason}", feed.Id, ex.GetType().Name);
            }
        }
    }
}
