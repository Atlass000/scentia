using System.Net;
using System.Net.Http.Json;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Scentia.Api.Tests.Support;
using Scentia.Catalog.Domain;
using Scentia.Catalog.Infrastructure;

namespace Scentia.Api.Tests;

public sealed class FeedParserTests
{
    private static byte[] Bytes(string json) => Encoding.UTF8.GetBytes(json);

    [Fact]
    public void A_well_formed_feed_is_read_and_unknown_shapes_are_errors()
    {
        var rows = FeedFetcher.Parse(Bytes("""{"offers":[{"gtin":"123","price":1200.5,"sizeMl":50,"url":"https://shop.example/a","inStock":true},{"variantId":"x","price":"cheap"}]}"""));
        Assert.Equal(2, rows.Count);
        Assert.Equal(1200.5m, rows[0].Price);
        Assert.Null(rows[1].Price); // a text price is not guessed
        Assert.Throws<InvalidOperationException>(() => FeedFetcher.Parse(Bytes("""{"items":[]}""")));
        Assert.Throws<InvalidOperationException>(() => FeedFetcher.Parse(Bytes("[]")));
        Assert.ThrowsAny<Exception>(() => FeedFetcher.Parse(Bytes("not json")));
    }

    private sealed class Fake(Func<HttpRequestMessage, HttpResponseMessage> answer) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) => Task.FromResult(answer(request));
    }

    private static readonly Seller Shop = new() { Id = "shop", Name = "Shop", SiteUrl = "https://shop.example" };

    [Fact]
    public async Task The_fetcher_refuses_other_hosts_redirects_and_huge_answers()
    {
        var ok = new FeedFetcher(new HttpClient(new Fake(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("""{"offers":[]}""") })));
        Assert.Empty(await ok.FetchAsync(new Feed { Url = "https://shop.example/feed.json" }, Shop, CancellationToken.None));

        await Assert.ThrowsAsync<InvalidOperationException>(() => ok.FetchAsync(new Feed { Url = "https://evil.example/feed.json" }, Shop, CancellationToken.None));
        await Assert.ThrowsAsync<InvalidOperationException>(() => ok.FetchAsync(new Feed { Url = "http://shop.example/feed.json" }, Shop, CancellationToken.None));

        var redirect = new FeedFetcher(new HttpClient(new Fake(_ => new HttpResponseMessage(HttpStatusCode.Found) { Headers = { Location = new Uri("https://evil.example/x") } })));
        await Assert.ThrowsAsync<InvalidOperationException>(() => redirect.FetchAsync(new Feed { Url = "https://shop.example/feed.json" }, Shop, CancellationToken.None));

        var huge = new FeedFetcher(new HttpClient(new Fake(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(new string(' ', 2_000_000)) })));
        await Assert.ThrowsAsync<InvalidOperationException>(() => huge.FetchAsync(new Feed { Url = "https://shop.example/feed.json" }, Shop, CancellationToken.None));

        var broken = new FeedFetcher(new HttpClient(new Fake(_ => new HttpResponseMessage(HttpStatusCode.InternalServerError))));
        await Assert.ThrowsAsync<HttpRequestException>(() => broken.FetchAsync(new Feed { Url = "https://shop.example/feed.json" }, Shop, CancellationToken.None));
    }
}

public sealed class FeedImporterTests(ApiFixture api) : IClassFixture<ApiFixture>
{
    private async Task<(string Variant, string Gtin)> SeedAsync(CatalogDb db)
    {
        var now = DateTimeOffset.UtcNow;
        var suffix = Guid.NewGuid().ToString("n")[..8];
        var brand = $"feed-house-{suffix}";
        var fragrance = $"{brand}--night";
        var gtin = string.Concat(Enumerable.Range(0, 13).Select(i => (char)('0' + (suffix[i % 8] % 10))));
        db.Brands.Add(new Brand { Id = brand, Name = "Feed House", Status = RecordStatus.Published, CreatedAt = now, UpdatedAt = now });
        db.FragrancesV2.Add(new FragranceV2
        {
            Id = fragrance, BrandId = brand, Name = "Night", Status = RecordStatus.Published, CreatedAt = now, UpdatedAt = now,
            Variants = [new Variant { Id = fragrance + "--edp", FragranceId = fragrance, Concentration = "EDP", Gtin = gtin }],
        });
        await db.SaveChangesAsync();
        return (fragrance + "--edp", gtin);
    }

    private static async Task<(Seller Seller, Feed Feed)> NewShopAsync(CatalogDb db, string type = OfferRules.SourceFeed)
    {
        var id = "shop-" + Guid.NewGuid().ToString("n")[..8];
        var seller = new Seller { Id = id, Name = id, SiteUrl = $"https://{id}.example", SourceType = type, CreatedAt = DateTimeOffset.UtcNow };
        var feed = new Feed { Id = id, SellerId = id, Url = $"https://{id}.example/feed.json", Enabled = true };
        db.Sellers.Add(seller);
        db.Feeds.Add(feed);
        await db.SaveChangesAsync();
        return (seller, feed);
    }

    [Fact]
    public async Task Rows_are_checked_matched_and_old_offers_the_feed_dropped_disappear()
    {
        using var scope = api.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<CatalogDb>();
        var importer = scope.ServiceProvider.GetRequiredService<FeedImporter>();
        var (variant, gtin) = await SeedAsync(db);
        var (seller, feed) = await NewShopAsync(db, OfferRules.SourceAffiliate);
        var site = seller.SiteUrl;

        var run = await importer.ApplyAsync(feed, seller,
        [
            new FeedRow(null, gtin, 1000, 50, site + "/a", true),         // matched by GTIN
            new FeedRow(variant, null, 2000, 100, site + "/b", null),     // matched by variant id
            new FeedRow(null, "0000000000000", 1000, 50, site + "/c", null), // no such GTIN
            new FeedRow(variant, null, 5, 30, site + "/d", null),          // absurd price
            new FeedRow(variant, null, 900, 30, "https://evil.example/e", null), // link off the shop's site
            new FeedRow(variant, null, 900, -1, site + "/f", null),        // bad size
        ], CancellationToken.None);
        Assert.Equal((2, 1, 3, 0, 0), (run.Updated, run.Unmatched, run.Rejected, run.Held, run.Removed));

        var offers = await db.Offers.AsNoTracking().Where(o => o.SellerId == seller.Id).ToListAsync();
        Assert.Equal(2, offers.Count);
        Assert.All(offers, o => { Assert.Equal("feed", o.Source); Assert.True(o.Sponsored); Assert.Equal("TRY", o.Currency); });

        // Next run: one row is gone, the other doubled in price (held), so the old price stays.
        db.ChangeTracker.Clear();
        var again = await importer.ApplyAsync(await db.Feeds.FirstAsync(f => f.Id == feed.Id), seller, [new FeedRow(null, gtin, 2500, 50, site + "/a", true)], CancellationToken.None);
        Assert.Equal((0, 1, 1), (again.Updated, again.Held, again.Removed));
        var left = await db.Offers.AsNoTracking().SingleAsync(o => o.SellerId == seller.Id);
        Assert.Equal(1000m, left.Price);

        // A normal change is taken and renews the check time.
        db.ChangeTracker.Clear();
        var third = await importer.ApplyAsync(await db.Feeds.FirstAsync(f => f.Id == feed.Id), seller, [new FeedRow(null, gtin, 1100, 50, site + "/a", true)], CancellationToken.None);
        Assert.Equal(1, third.Updated);
        Assert.Equal(1100m, (await db.Offers.AsNoTracking().SingleAsync(o => o.SellerId == seller.Id)).Price);
    }
}

/// <summary>The feed fetcher answers from memory, so no test reaches the network.</summary>
public sealed class FeedRunnerFixture : ApiFixture
{
    public HttpStatusCode Status { get; set; } = HttpStatusCode.InternalServerError;
    public string Body { get; set; } = "{}";

    protected override void ConfigureTestServices(IServiceCollection services) =>
        services.AddHttpClient<FeedFetcher>().ConfigurePrimaryHttpMessageHandler(() => new Answer(this));

    private sealed class Answer(FeedRunnerFixture fixture) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) =>
            Task.FromResult(new HttpResponseMessage(fixture.Status) { Content = new StringContent(fixture.Body) });
    }
}

public sealed class FeedRunnerTests(FeedRunnerFixture api) : IClassFixture<FeedRunnerFixture>
{
    [Fact]
    public async Task A_failing_feed_keeps_the_old_price_without_renewing_it_and_a_good_run_refreshes_it()
    {
        var now = DateTimeOffset.UtcNow;
        var suffix = Guid.NewGuid().ToString("n")[..8];
        var fragrance = $"runner-house-{suffix}--night";
        var variant = fragrance + "--edp";
        var id = "shop-" + suffix;
        var old = now.AddHours(-30);
        using (var scope = api.Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<CatalogDb>();
            db.Brands.Add(new Brand { Id = $"runner-house-{suffix}", Name = "Runner House", Status = RecordStatus.Published, CreatedAt = now, UpdatedAt = now });
            db.FragrancesV2.Add(new FragranceV2 { Id = fragrance, BrandId = $"runner-house-{suffix}", Name = "Night", Status = RecordStatus.Published, CreatedAt = now, UpdatedAt = now, Variants = [new Variant { Id = variant, FragranceId = fragrance }] });
            db.Sellers.Add(new Seller { Id = id, Name = id, SiteUrl = $"https://{id}.example", SourceType = "feed", CreatedAt = now });
            db.Feeds.Add(new Feed { Id = id, SellerId = id, Url = $"https://{id}.example/feed.json", Enabled = true });
            db.Offers.Add(new Offer { Id = Guid.NewGuid().ToString("N"), VariantId = variant, SellerId = id, Seller = id, Url = $"https://{id}.example/a", Price = 1000, Currency = "TRY", Source = "feed", SizeMl = 50, CheckedAt = old });
            await db.SaveChangesAsync();
        }

        var runner = new FeedRunner(api.Factory.Services.GetRequiredService<IServiceScopeFactory>(), new Microsoft.Extensions.Configuration.ConfigurationBuilder().Build(),
            TimeProvider.System, Microsoft.Extensions.Logging.Abstractions.NullLogger<FeedRunner>.Instance);

        api.Status = HttpStatusCode.InternalServerError;
        await runner.RunOnceAsync(CancellationToken.None);
        using (var scope = api.Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<CatalogDb>();
            var offer = await db.Offers.AsNoTracking().SingleAsync(o => o.SellerId == id);
            Assert.Equal(old, offer.CheckedAt, TimeSpan.FromSeconds(1)); // not renewed
            Assert.Equal(1000m, offer.Price);
            Assert.Equal("failed", (await db.Feeds.AsNoTracking().SingleAsync(f => f.Id == id)).LastStatus);
        }

        api.Status = HttpStatusCode.OK;
        api.Body = $$"""{"offers":[{"variantId":"{{variant}}","price":1100,"sizeMl":50,"url":"https://{{id}}.example/a"}]}""";
        await runner.RunOnceAsync(CancellationToken.None);
        using (var scope = api.Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<CatalogDb>();
            var offer = await db.Offers.AsNoTracking().SingleAsync(o => o.SellerId == id);
            Assert.Equal(1100m, offer.Price);
            Assert.True(DateTimeOffset.UtcNow - offer.CheckedAt < TimeSpan.FromMinutes(5));
            Assert.Equal("ok", (await db.Feeds.AsNoTracking().SingleAsync(f => f.Id == id)).LastStatus);
            Assert.Single(await db.FeedRuns.AsNoTracking().Where(r => r.FeedId == id).ToListAsync());
        }
    }
}

public sealed class FeedAdminTests(AdminFixture api) : IClassFixture<AdminFixture>
{
    [Fact]
    public async Task Setting_a_feed_needs_the_password_and_the_address_must_be_on_the_shops_site()
    {
        var admin = await AdminHelpers.MakeAdminAsync(api, await TestUsers.SignedInAsync(api));
        var name = "Feed Shop " + Guid.NewGuid().ToString("N")[..6];
        var created = await AdminHelpers.Json(await AdminHelpers.Post(admin, "/api/v1/admin/sellers", new { name, siteUrl = "https://feedshop.example" }));
        var id = created.GetProperty("id").GetString();

        async Task<HttpStatusCode> Put(string url, string password) =>
            (await admin.Client.PutAsJsonAsync($"/api/v1/admin/sellers/{id}/feed", new { url, enabled = true, password })).StatusCode;

        Assert.Equal(HttpStatusCode.Forbidden, await Put("https://feedshop.example/feed.json", "wrong"));
        Assert.Equal(HttpStatusCode.BadRequest, await Put("https://evil.example/feed.json", admin.Password));
        Assert.Equal(HttpStatusCode.BadRequest, await Put("http://feedshop.example/feed.json", admin.Password));
        Assert.Equal(HttpStatusCode.NoContent, await Put("https://feedshop.example/feed.json", admin.Password));

        var feeds = await AdminHelpers.Json(await admin.Client.GetAsync("/api/v1/admin/feeds"));
        Assert.Contains(feeds.EnumerateArray(), f => f.GetProperty("sellerId").GetString() == id && f.GetProperty("enabled").GetBoolean());
        Assert.Contains("feed.save", (await AdminHelpers.Json(await admin.Client.GetAsync("/api/v1/admin/audit"))).ToString());
    }
}
