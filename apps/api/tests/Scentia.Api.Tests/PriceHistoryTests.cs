using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Scentia.Api.Tests.Support;
using Scentia.Catalog.Application;
using Scentia.Catalog.Domain;
using Scentia.Catalog.Infrastructure;
using Scentia.Contracts;

namespace Scentia.Api.Tests;

internal sealed class TestClock(DateTimeOffset start) : TimeProvider
{
    public DateTimeOffset Now { get; set; } = start;

    public override DateTimeOffset GetUtcNow() => Now;
}

public sealed class PriceHistoryRulesTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 20, 12, 0, 0, TimeSpan.Zero);

    private static OfferPricePoint P(int daysAgo, decimal price, bool retracted = false) =>
        new() { VariantId = "v", SellerId = "s", SizeMl = 50, Price = price, SeenAt = Now.AddDays(-daysAgo), Retracted = retracted };

    [Fact]
    public void Nothing_is_shown_under_three_points_or_before_the_first_point_is_two_weeks_old()
    {
        Assert.True(PriceHistoryRules.Compute([], Now).Building);
        Assert.True(PriceHistoryRules.Compute([P(40, 1000), P(20, 1100)], Now).Building); // two points
        Assert.True(PriceHistoryRules.Compute([P(13, 1000), P(7, 1100), P(2, 1200)], Now).Building); // first point 13 days old
        Assert.False(PriceHistoryRules.Compute([P(14, 1000), P(7, 1100), P(2, 1200)], Now).Building);
    }

    [Fact]
    public void Thirty_and_ninety_day_extremes_are_worked_out_from_the_points_in_each_window()
    {
        var history = PriceHistoryRules.Compute([P(80, 900), P(50, 1500), P(20, 1100), P(10, 1300), P(1, 1200)], Now);
        Assert.False(history.Building);
        var d30 = history.Windows.Single(w => w.Days == 30);
        // The price in effect when the window began (1500, seen 50 days ago) counts as a price we saw.
        Assert.Equal((1100m, 1500m, 4), (d30.Min, d30.Max, d30.Points));
        var d90 = history.Windows.Single(w => w.Days == 90);
        Assert.Equal((900m, 1500m, 5), (d90.Min, d90.Max, d90.Points));
        Assert.Equal(Now.AddDays(-80), d90.MinSince);
    }

    [Fact]
    public void A_retracted_point_is_ignored_and_a_window_without_enough_points_is_left_out()
    {
        var history = PriceHistoryRules.Compute([P(60, 1000), P(40, 50, retracted: true), P(31, 1100), P(5, 1200)], Now);
        Assert.DoesNotContain(history.Windows, w => w.Min == 50);
        Assert.Equal([90], history.Windows.Select(w => w.Days)); // the 30 day window holds only two points
    }
}

public sealed class PriceHistoryStoreTests(ApiFixture api) : IClassFixture<ApiFixture>
{
    private static readonly DateTimeOffset Start = new(2026, 12, 20, 9, 0, 0, TimeSpan.Zero);

    private sealed record Shop(Seller Seller, Feed Feed, string Variant, string Fragrance);

    private static async Task<Shop> SeedAsync(CatalogDb db, bool keepHistory = true)
    {
        var suffix = Guid.NewGuid().ToString("n")[..8];
        var brand = $"history-house-{suffix}";
        var fragrance = $"{brand}--night";
        db.Brands.Add(new Brand { Id = brand, Name = "History House", Status = RecordStatus.Published, CreatedAt = Start, UpdatedAt = Start });
        db.FragrancesV2.Add(new FragranceV2
        {
            Id = fragrance, BrandId = brand, Name = "Night", Status = RecordStatus.Published, CreatedAt = Start, UpdatedAt = Start,
            Variants = [new Variant { Id = fragrance + "--edp", FragranceId = fragrance, Concentration = "EDP" }],
        });
        var id = "shop-" + suffix;
        var seller = new Seller { Id = id, Name = id, SiteUrl = $"https://{id}.example", SourceType = OfferRules.SourceFeed, CreatedAt = Start, KeepHistory = keepHistory, Note = "answer on file" };
        var feed = new Feed { Id = id, SellerId = id, Url = seller.SiteUrl + "/f.json", Enabled = true };
        db.Sellers.Add(seller);
        db.Feeds.Add(feed);
        await db.SaveChangesAsync();
        return new Shop(seller, feed, fragrance + "--edp", fragrance);
    }

    private static async Task<FeedRun> Import(CatalogDb db, TestClock clock, Shop shop, decimal price)
    {
        db.ChangeTracker.Clear();
        return await new FeedImporter(db, clock).ApplyAsync(await db.Feeds.FirstAsync(f => f.Id == shop.Feed.Id), shop.Seller,
            [new FeedRow(shop.Variant, null, price, 50, shop.Seller.SiteUrl + "/p", true)], CancellationToken.None);
    }

    private static Task<List<OfferPricePoint>> Points(CatalogDb db, Shop shop) =>
        db.PricePoints.AsNoTracking().Where(p => p.SellerId == shop.Seller.Id).OrderBy(p => p.SeenAt).ThenBy(p => p.Id).ToListAsync();

    [Fact]
    public async Task A_point_is_written_for_the_first_price_and_for_changes_only_and_a_held_jump_writes_nothing()
    {
        using var scope = api.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<CatalogDb>();
        var clock = new TestClock(Start);
        var shop = await SeedAsync(db);

        await Import(db, clock, shop, 1000);
        Assert.Equal([1000m], (await Points(db, shop)).Select(p => p.Price));
        clock.Now = Start.AddMinutes(60);
        await Import(db, clock, shop, 1000); // same price
        Assert.Single(await Points(db, shop));
        clock.Now = Start.AddMinutes(120);
        await Import(db, clock, shop, 1100);
        Assert.Equal([1000m, 1100m], (await Points(db, shop)).Select(p => p.Price));

        clock.Now = Start.AddMinutes(180);
        var held = await Import(db, clock, shop, 5000); // more than 60 percent: held, not accepted
        Assert.Equal(1, held.Held);
        Assert.Equal(2, (await Points(db, shop)).Count);
    }

    [Fact]
    public async Task Five_changes_in_one_day_keep_four_points_and_the_last_change_replaces_the_fourth()
    {
        using var scope = api.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<CatalogDb>();
        var clock = new TestClock(Start);
        var shop = await SeedAsync(db);
        decimal[] prices = [1000, 1100, 1200, 1300, 1400];
        foreach (var price in prices)
        {
            await Import(db, clock, shop, price);
            clock.Now = clock.Now.AddMinutes(30);
        }

        var points = await Points(db, shop);
        Assert.Equal([1000m, 1100m, 1200m, 1400m], points.Select(p => p.Price));
    }

    [Fact]
    public async Task A_shop_without_a_yes_stores_nothing_and_deleting_a_shop_deletes_its_points()
    {
        using var scope = api.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<CatalogDb>();
        var clock = new TestClock(Start);
        var silent = await SeedAsync(db, keepHistory: false);
        await Import(db, clock, silent, 1000);
        Assert.Empty(await Points(db, silent));
        Assert.Single(await db.Offers.Where(o => o.SellerId == silent.Seller.Id).ToListAsync()); // the price itself still works

        var shop = await SeedAsync(db);
        await Import(db, clock, shop, 1000);
        Assert.Single(await Points(db, shop));
        db.ChangeTracker.Clear();
        db.Sellers.Remove(await db.Sellers.SingleAsync(s => s.Id == shop.Seller.Id));
        await db.SaveChangesAsync();
        Assert.Empty(await Points(db, shop));
    }

    [Fact]
    public async Task Retention_drops_old_points_but_keeps_the_newest_one_older_than_the_limit_and_is_safe_to_repeat()
    {
        using var scope = api.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<CatalogDb>();
        var shop = await SeedAsync(db);
        OfferPricePoint P(int daysAgo, decimal price) => new() { VariantId = shop.Variant, SellerId = shop.Seller.Id, SizeMl = 50, Price = price, SeenAt = Start.AddDays(-daysAgo) };
        db.PricePoints.AddRange(P(400, 900), P(300, 950), P(200, 1000), P(100, 1100), P(5, 1200));
        await db.SaveChangesAsync();

        var task = new CatalogRetention(db);
        await task.RunAsync(Start, CancellationToken.None);
        Assert.Equal([1000m, 1100m, 1200m], (await Points(db, shop)).Select(p => p.Price));
        Assert.Equal(0, await task.RunAsync(Start, CancellationToken.None));
    }

    [Fact]
    public async Task Review_rows_expire_after_30_unseen_days_and_are_deleted_90_days_later()
    {
        using var scope = api.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<CatalogDb>();
        var shop = await SeedAsync(db);
        MatchCandidate C(string key, string status, int unseenDays) => new()
        {
            Id = Guid.NewGuid(), SellerId = shop.Seller.Id, RowKey = key, FeedBrand = "b", FeedName = "n", Url = shop.Seller.SiteUrl + "/p", Status = status, CreatedAt = Start.AddDays(-unseenDays), LastSeenAt = Start.AddDays(-unseenDays),
        };
        db.MatchCandidates.AddRange(C("fresh", "pending", 5), C("stale", "pending", 31), C("old-reject", "rejected", 40), C("gone", "expired", 125), C("kept", "confirmed", 200));
        await db.SaveChangesAsync();

        await new CatalogRetention(db).RunAsync(Start, CancellationToken.None);
        var left = await db.MatchCandidates.AsNoTracking().Where(c => c.SellerId == shop.Seller.Id).ToDictionaryAsync(c => c.RowKey, c => c.Status);
        Assert.Equal(("pending", "expired", "expired", "confirmed"), (left["fresh"], left["stale"], left["old-reject"], left["kept"]));
        Assert.False(left.ContainsKey("gone"));
    }

    private static IConfiguration Config(bool on) => new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Prices:HistoryEnabled"] = on ? "true" : "false" }).Build();

    [Fact]
    public async Task The_public_history_is_absent_when_the_switch_is_off_or_the_shop_did_not_allow_it_or_the_price_is_hidden_and_shown_with_enough_data()
    {
        using var scope = api.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<CatalogDb>();
        var now = Start.AddDays(60);
        var shop = await SeedAsync(db);
        var quiet = await SeedAsync(db, keepHistory: false);
        db.Offers.AddRange(
            new Offer { Id = Guid.NewGuid().ToString("N"), VariantId = shop.Variant, SellerId = shop.Seller.Id, Seller = shop.Seller.Name, Url = shop.Seller.SiteUrl + "/p", Price = 1200, Currency = "TRY", SizeMl = 50, Source = "feed", CheckedAt = now },
            new Offer { Id = Guid.NewGuid().ToString("N"), VariantId = quiet.Variant, SellerId = quiet.Seller.Id, Seller = quiet.Seller.Name, Url = quiet.Seller.SiteUrl + "/p", Price = 1200, Currency = "TRY", SizeMl = 50, Source = "feed", CheckedAt = now });
        OfferPricePoint P(Shop s, int daysAgo, decimal price) => new() { VariantId = s.Variant, SellerId = s.Seller.Id, SizeMl = 50, Price = price, SeenAt = now.AddDays(-daysAgo) };
        db.PricePoints.AddRange(P(shop, 50, 1000), P(shop, 20, 1400), P(shop, 3, 1200));
        await db.SaveChangesAsync();
        var clock = new TestClock(now);

        var off = await new CatalogOffers(db, clock, Config(false)).GetPublicAsync(shop.Fragrance, CancellationToken.None);
        Assert.Null(off!.Offers.Single().History);

        var on = await new CatalogOffers(db, clock, Config(true)).GetPublicAsync(shop.Fragrance, CancellationToken.None);
        var history = on!.Offers.Single().History!;
        Assert.False(history.Building);
        var d30 = history.Windows.Single(w => w.Days == 30);
        Assert.Equal((1000m, 1400m), (d30.Min, d30.Max)); // 1000 was in effect when the 30 day window began

        Assert.Null((await new CatalogOffers(db, clock, Config(true)).GetPublicAsync(quiet.Fragrance, CancellationToken.None))!.Offers.Single().History);

        // Older than 72 hours: the price is hidden, so its history is too.
        await db.Offers.Where(o => o.SellerId == shop.Seller.Id).ExecuteUpdateAsync(o => o.SetProperty(x => x.CheckedAt, now.AddHours(-80)));
        var hidden = (await new CatalogOffers(db, clock, Config(true)).GetPublicAsync(shop.Fragrance, CancellationToken.None))!.Offers.Single();
        Assert.Null(hidden.Price);
        Assert.Null(hidden.History);
    }

    [Fact]
    public async Task The_public_offers_json_has_no_history_field_while_the_switch_is_off()
    {
        var shop = await Task.Run(async () => { using var s = api.Factory.Services.CreateScope(); return await SeedAsync(s.ServiceProvider.GetRequiredService<CatalogDb>()); });
        using (var scope = api.Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<CatalogDb>();
            db.Offers.Add(new Offer { Id = Guid.NewGuid().ToString("N"), VariantId = shop.Variant, SellerId = shop.Seller.Id, Seller = shop.Seller.Name, Url = shop.Seller.SiteUrl + "/p", Price = 1200, Currency = "TRY", SizeMl = 50, Source = "feed", CheckedAt = DateTimeOffset.UtcNow });
            await db.SaveChangesAsync();
        }

        var text = await TestUsers.NewClient(api).GetStringAsync($"/api/v1/fragrances/{shop.Fragrance}/offers");
        Assert.Contains("\"offers\"", text);
        Assert.DoesNotContain("\"history\"", text, StringComparison.OrdinalIgnoreCase);
    }
}
