using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Scentia.Api.Tests.Support;
using Scentia.Catalog.Domain;
using Scentia.Catalog.Infrastructure;

namespace Scentia.Api.Tests;

public sealed class OfferRulesTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 19, 12, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(0, "fresh")]
    [InlineData(23.9, "fresh")]
    [InlineData(24, "stale")]
    [InlineData(71.9, "stale")]
    [InlineData(72, "hidden")]
    [InlineData(500, "hidden")]
    [InlineData(-3, "fresh")]
    public void A_price_is_shown_normally_with_a_warning_or_hidden_by_its_age(double hours, string expected) =>
        Assert.Equal(expected, OfferRules.Freshness(Now.AddHours(-hours), Now));

    [Theory]
    [InlineData(49.99, false)]
    [InlineData(50, true)]
    [InlineData(2450, true)]
    [InlineData(100000, true)]
    [InlineData(100000.01, false)]
    [InlineData(-5, false)]
    public void Absurd_prices_are_refused(double price, bool valid) => Assert.Equal(valid, OfferRules.ValidPrice((decimal)price));

    [Theory]
    [InlineData("https://www.shop.example/p/oud", "https://shop.example", true)]
    [InlineData("https://shop.example/p/oud", "https://www.shop.example", true)]
    [InlineData("https://m.shop.example/p/oud", "https://shop.example", true)]
    [InlineData("http://shop.example/p/oud", "https://shop.example", false)]
    [InlineData("https://evil.example/p/oud", "https://shop.example", false)]
    [InlineData("https://shop.example.evil.example/p", "https://shop.example", false)]
    [InlineData("https://evilshop.example/p", "https://shop.example", false)]
    [InlineData("https://user:pw@shop.example/p", "https://shop.example", false)]
    [InlineData("javascript:alert(1)", "https://shop.example", false)]
    [InlineData("//shop.example/p", "https://shop.example", false)]
    [InlineData("", "https://shop.example", false)]
    public void A_link_must_be_https_and_on_the_sellers_own_site(string link, string site, bool ok) =>
        Assert.Equal(ok, OfferRules.LinkOnSellerSite(link, site));

    [Fact]
    public void Seller_names_and_sites_are_checked()
    {
        Assert.True(OfferRules.ValidName("Parfüm Evi"));
        Assert.False(OfferRules.ValidName("<b>x</b>"));
        Assert.False(OfferRules.ValidName("x"));
        Assert.True(OfferRules.ValidSiteUrl("https://shop.example"));
        Assert.False(OfferRules.ValidSiteUrl("http://shop.example"));
        Assert.False(OfferRules.ValidSiteUrl("https://localhost"));
        Assert.Equal("parf-m-evi", OfferRules.Slug("Parfüm Evi"));
    }
}

public sealed class OfferApiTests(AdminFixture api) : IClassFixture<AdminFixture>
{
    private async Task<(string Fragrance, string Variant)> SeedPublishedAsync()
    {
        using var scope = api.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<CatalogDb>();
        var now = DateTimeOffset.UtcNow;
        var suffix = Guid.NewGuid().ToString("n")[..8];
        var brand = $"offer-house-{suffix}";
        var fragrance = $"{brand}--night";
        db.Brands.Add(new Brand { Id = brand, Name = "Offer House", Status = RecordStatus.Published, CreatedAt = now, UpdatedAt = now });
        db.FragrancesV2.Add(new FragranceV2
        {
            Id = fragrance, BrandId = brand, Name = "Night", Status = RecordStatus.Published, CreatedAt = now, UpdatedAt = now,
            Variants = [new Variant { Id = fragrance + "--edp", FragranceId = fragrance, Concentration = "EDP" }],
        });
        await db.SaveChangesAsync();
        return (fragrance, fragrance + "--edp");
    }

    private static async Task<string> NewSellerAsync(TestUser admin, string site = "https://shop.example")
    {
        var name = "Shop " + Guid.NewGuid().ToString("N")[..8];
        var response = await AdminHelpers.Post(admin, "/api/v1/admin/sellers", new { name, siteUrl = site });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await AdminHelpers.Json(response)).GetProperty("id").GetString()!;
    }

    private async Task<TestUser> AdminAsync() => await AdminHelpers.MakeAdminAsync(api, await TestUsers.SignedInAsync(api));

    private static Task<HttpResponseMessage> Put(TestUser admin, string variant, string seller, string url, decimal price, int? size = 50) =>
        admin.Client.PutAsJsonAsync("/api/v1/admin/offers", new { variantId = variant, sellerId = seller, url, price, sizeMl = size, inStock = true });

    private async Task<JsonElement> PublicOffers(string fragrance)
    {
        var response = await TestUsers.NewClient(api).GetAsync($"/api/v1/fragrances/{fragrance}/offers");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("max-age=300", response.Headers.CacheControl?.ToString());
        return await AdminHelpers.Json(response);
    }

    [Fact]
    public async Task An_admin_adds_a_price_and_the_public_sees_it_cheapest_first()
    {
        var (fragrance, variant) = await SeedPublishedAsync();
        var admin = await AdminAsync();
        var cheap = await NewSellerAsync(admin);
        var dear = await NewSellerAsync(admin);
        Assert.Equal(HttpStatusCode.OK, (await Put(admin, variant, dear, "https://shop.example/dear", 2900)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Put(admin, variant, cheap, "https://www.shop.example/cheap", 2450.5m)).StatusCode);

        var offers = (await PublicOffers(fragrance)).GetProperty("offers");
        Assert.Equal(2, offers.GetArrayLength());
        Assert.Equal(2450.5m, offers[0].GetProperty("price").GetDecimal());
        Assert.Equal("fresh", offers[0].GetProperty("freshness").GetString());
        Assert.Equal("TRY", offers[0].GetProperty("currency").GetString());
        Assert.Equal("EDP", offers[0].GetProperty("variant").GetString());
        Assert.DoesNotContain("userId", offers.ToString(), StringComparison.OrdinalIgnoreCase);

        // The same shop, variant and size again replaces the row.
        await Put(admin, variant, cheap, "https://shop.example/cheap", 2400);
        offers = (await PublicOffers(fragrance)).GetProperty("offers");
        Assert.Equal(2, offers.GetArrayLength());
        Assert.Equal(2400m, offers[0].GetProperty("price").GetDecimal());
    }

    [Fact]
    public async Task A_price_older_than_72_hours_is_hidden_but_the_link_stays()
    {
        var (fragrance, variant) = await SeedPublishedAsync();
        var admin = await AdminAsync();
        var seller = await NewSellerAsync(admin);
        await Put(admin, variant, seller, "https://shop.example/old", 1500);

        using (var scope = api.Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<CatalogDb>();
            await db.Offers.Where(o => o.VariantId == variant).ExecuteUpdateAsync(o => o.SetProperty(x => x.CheckedAt, DateTimeOffset.UtcNow.AddHours(-80)));
        }

        var offer = (await PublicOffers(fragrance)).GetProperty("offers")[0];
        Assert.Equal(JsonValueKind.Null, offer.GetProperty("price").ValueKind);
        Assert.Equal("hidden", offer.GetProperty("freshness").GetString());
        Assert.Equal("https://shop.example/old", offer.GetProperty("url").GetString());

        using (var scope = api.Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<CatalogDb>();
            await db.Offers.Where(o => o.VariantId == variant).ExecuteUpdateAsync(o => o.SetProperty(x => x.CheckedAt, DateTimeOffset.UtcNow.AddHours(-30)));
        }

        Assert.Equal("stale", (await PublicOffers(fragrance)).GetProperty("offers")[0].GetProperty("freshness").GetString());
    }

    [Fact]
    public async Task Bad_prices_off_site_links_and_unknown_ids_are_refused()
    {
        var (_, variant) = await SeedPublishedAsync();
        var admin = await AdminAsync();
        var seller = await NewSellerAsync(admin);

        Assert.Equal(HttpStatusCode.BadRequest, (await Put(admin, variant, seller, "https://shop.example/a", 10)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Put(admin, variant, seller, "https://shop.example/a", 9_999_999)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Put(admin, variant, seller, "https://evil.example/a", 1000)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Put(admin, variant, seller, "http://shop.example/a", 1000)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Put(admin, variant, seller, "https://shop.example/a", 1000, size: -5)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Put(admin, "no-such-variant", seller, "https://shop.example/a", 1000)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Put(admin, variant, "no-such-seller", "https://shop.example/a", 1000)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await AdminHelpers.Post(admin, "/api/v1/admin/sellers", new { name = "<script>", siteUrl = "https://x.example" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await AdminHelpers.Post(admin, "/api/v1/admin/sellers", new { name = "Fine Name", siteUrl = "http://plain.example" })).StatusCode);
    }

    [Fact]
    public async Task Pausing_a_seller_needs_the_password_and_hides_its_prices()
    {
        var (fragrance, variant) = await SeedPublishedAsync();
        var admin = await AdminAsync();
        var seller = await NewSellerAsync(admin);
        await Put(admin, variant, seller, "https://shop.example/a", 1000);

        Assert.Equal(HttpStatusCode.Forbidden, (await AdminHelpers.Post(admin, $"/api/v1/admin/sellers/{seller}/status", new { status = "paused", password = "wrong" })).StatusCode);
        Assert.Equal(1, (await PublicOffers(fragrance)).GetProperty("offers").GetArrayLength());

        Assert.Equal(HttpStatusCode.NoContent, (await AdminHelpers.Post(admin, $"/api/v1/admin/sellers/{seller}/status", new { status = "paused", password = admin.Password })).StatusCode);
        Assert.Equal(0, (await PublicOffers(fragrance)).GetProperty("offers").GetArrayLength());

        // A paused shop cannot get new prices.
        Assert.Equal(HttpStatusCode.BadRequest, (await Put(admin, variant, seller, "https://shop.example/b", 1000, 100)).StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await AdminHelpers.Post(admin, $"/api/v1/admin/sellers/{seller}/status", new { status = "active", password = admin.Password })).StatusCode);
        Assert.Equal(1, (await PublicOffers(fragrance)).GetProperty("offers").GetArrayLength());
        Assert.Equal(HttpStatusCode.NotFound, (await AdminHelpers.Post(admin, "/api/v1/admin/sellers/none/status", new { status = "paused", password = admin.Password })).StatusCode);
    }

    [Fact]
    public async Task Unpublished_and_unknown_fragrances_show_no_offers_and_changes_are_audited()
    {
        var anonymous = TestUsers.NewClient(api);
        Assert.Equal(HttpStatusCode.NotFound, (await anonymous.GetAsync("/api/v1/fragrances/no-such--thing/offers")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await anonymous.GetAsync("/api/v1/fragrances/%3Cscript%3E/offers")).StatusCode);

        var (fragrance, variant) = await SeedPublishedAsync();
        var admin = await AdminAsync();
        var seller = await NewSellerAsync(admin);
        var saved = await AdminHelpers.Json(await Put(admin, variant, seller, "https://shop.example/a", 1000));
        var id = saved.GetProperty("id").GetString();

        var listed = await AdminHelpers.Json(await admin.Client.GetAsync($"/api/v1/admin/fragrances/{fragrance}/offers"));
        Assert.Equal(1, listed.GetProperty("offers").GetArrayLength());
        Assert.Equal(HttpStatusCode.NoContent, (await admin.Client.DeleteAsync($"/api/v1/admin/offers/{id}")).StatusCode);
        Assert.Equal(0, (await PublicOffers(fragrance)).GetProperty("offers").GetArrayLength());

        var audit = (await AdminHelpers.Json(await admin.Client.GetAsync("/api/v1/admin/audit"))).ToString();
        Assert.Contains("seller.create", audit);
        Assert.Contains("offer.save", audit);
        Assert.Contains("offer.remove", audit);
    }
}
