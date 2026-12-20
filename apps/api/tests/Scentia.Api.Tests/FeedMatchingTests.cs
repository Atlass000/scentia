using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Scentia.Api.Tests.Support;
using Scentia.Catalog.Application;
using Scentia.Catalog.Domain;
using Scentia.Catalog.Infrastructure;
using Scentia.Contracts;

namespace Scentia.Api.Tests;

public sealed class FeedMatchingRulesTests
{
    private static MatchTarget T(string id, string brand, string name, string? conc, int variants = 1) =>
        FeedMatching.Target(id, "f-" + name, brand, name, conc, null, variants);

    [Fact]
    public void Turkish_letters_accents_and_shop_abbreviations_fold_to_the_same_key()
    {
        Assert.Equal(FeedMatching.Key("Maison Francis Kurkdjian"), FeedMatching.Key("MAİSON FRANCİS KURKDJİAN"));
        Assert.Equal(FeedMatching.Key("Parfüm Çiçeği"), FeedMatching.Key("parfum cicegi"));
        Assert.Equal("sauvage eau de parfum", FeedMatching.Key("Sauvage EDP"));
        Assert.Equal("sauvage", FeedMatching.NameWithoutBrand("dior", "dior sauvage"));
    }

    [Fact]
    public void Exact_needs_one_variant_and_the_right_concentration()
    {
        var targets = new[] { T("a--edp", "Dior", "Sauvage", "EDP", 2), T("a--edt", "Dior", "Sauvage", "EDT", 2) };
        Assert.Equal(("a--edp", false), FeedMatching.Exact("dior", FeedMatching.Key("Sauvage EDP"), targets));
        Assert.Equal((null, false), FeedMatching.Exact("dior", FeedMatching.Key("Sauvage Elixir"), targets));
        // The bare name fits both variants, so it is not an exact match.
        Assert.Equal((null, false), FeedMatching.Exact("dior", "sauvage", targets));
        // A fragrance with one variant may be named without its concentration.
        Assert.Equal(("b--edp", false), FeedMatching.Exact("dior", "fahrenheit", [T("b--edp", "Dior", "Fahrenheit", "EDP")]));
    }

    [Fact]
    public void Candidates_need_the_same_brand_and_close_words_and_are_capped_at_three()
    {
        var targets = Enumerable.Range(0, 5).Select(i => T($"v{i}", "Dior", "Sauvage", $"Version {i}", 5)).Append(T("other", "Chanel", "Sauvage", "EDP")).ToList();
        var options = FeedMatching.Candidates("dior", "sauvage", targets);
        Assert.Equal(3, options.Count);
        Assert.DoesNotContain(options, o => o.VariantId == "other");
        Assert.Empty(FeedMatching.Candidates("hermes", "sauvage", targets));
        Assert.Empty(FeedMatching.Candidates("dior", "completely unrelated words here", targets));

        var edp = FeedMatching.Candidates("dior", FeedMatching.Key("Sauvage EDT"), [T("x--edp", "Dior", "Sauvage", "EDP")]);
        Assert.Contains("concentration_differs", edp.Single().Reasons);
        Assert.True(edp.Single().Confidence >= FeedMatching.QueueThreshold);
    }

    [Fact]
    public void Shop_text_is_cleaned_and_hostile_text_is_only_text()
    {
        Assert.Null(FeedMatching.CleanText("<script>alert(1)</script>"));
        Assert.Null(FeedMatching.CleanText("x"));
        Assert.Null(FeedMatching.CleanText(new string('a', 101)));
        Assert.Equal("Night", FeedMatching.CleanText("  Night\u0000 "));
        Assert.Equal("'; DROP TABLE offers; --", FeedMatching.CleanText("'; DROP TABLE offers; --"));
        Assert.Equal(FeedMatching.RowKey("s", "dior", "sauvage", 50), FeedMatching.RowKey("s", "dior", "sauvage", 50));
        Assert.NotEqual(FeedMatching.RowKey("s", "dior", "sauvage", 50), FeedMatching.RowKey("s", "dior", "sauvage", 100));
    }
}

public sealed class FeedMatchingImportTests(ApiFixture api) : IClassFixture<ApiFixture>
{
    private sealed record Seeded(string Brand, string Night, string Day, string DayEdp, string DayEdt);

    /// <summary>A brand with a one-variant "Night" and a two-variant "Day". The brand name is unique, because matching is by name.</summary>
    private static async Task<Seeded> SeedAsync(CatalogDb db)
    {
        var now = DateTimeOffset.UtcNow;
        var suffix = string.Concat(Guid.NewGuid().ToString("n")[..8].Select(c => (char)('a' + c % 26)));
        var brandId = "match-house-" + suffix;
        db.Brands.Add(new Brand { Id = brandId, Name = "Match House " + suffix, Status = RecordStatus.Published, CreatedAt = now, UpdatedAt = now });
        FragranceV2 F(string name, params string[] conc) => new()
        {
            Id = $"{brandId}--{name.ToLowerInvariant()}", BrandId = brandId, Name = name, Status = RecordStatus.Published, CreatedAt = now, UpdatedAt = now,
            Variants = conc.Select(c => new Variant { Id = $"{brandId}--{name.ToLowerInvariant()}--{c.ToLowerInvariant()}", FragranceId = $"{brandId}--{name.ToLowerInvariant()}", Concentration = c }).ToList(),
        };
        db.FragrancesV2.AddRange(F("Night", "EDP"), F("Day", "EDP", "EDT"));
        await db.SaveChangesAsync();
        return new Seeded("Match House " + suffix, $"{brandId}--night--edp", $"{brandId}--day", $"{brandId}--day--edp", $"{brandId}--day--edt");
    }

    private static async Task<(Seller Seller, Feed Feed)> NewShopAsync(CatalogDb db, bool keepHistory = false)
    {
        var id = "shop-" + Guid.NewGuid().ToString("n")[..8];
        var seller = new Seller { Id = id, Name = id, SiteUrl = $"https://{id}.example", SourceType = OfferRules.SourceFeed, CreatedAt = DateTimeOffset.UtcNow, KeepHistory = keepHistory, Note = "written answer: docs/INTEGRATIONS.md" };
        var feed = new Feed { Id = id, SellerId = id, Url = $"https://{id}.example/feed.json", Enabled = true };
        db.Sellers.Add(seller);
        db.Feeds.Add(feed);
        await db.SaveChangesAsync();
        return (seller, feed);
    }

    private static Task<FeedRun> Run(IServiceProvider sp, CatalogDb db, Feed feed, Seller seller, params FeedRow[] rows)
    {
        db.ChangeTracker.Clear();
        return sp.GetRequiredService<FeedImporter>().ApplyAsync(feed, seller, rows, CancellationToken.None);
    }

    [Fact]
    public async Task An_exact_brand_name_and_size_links_a_row_by_itself_and_a_missing_size_does_not()
    {
        using var scope = api.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<CatalogDb>();
        var s = await SeedAsync(db);
        var (seller, feed) = await NewShopAsync(db);
        var site = seller.SiteUrl;

        var run = await Run(scope.ServiceProvider, db, feed, seller,
            new FeedRow(null, null, 1500, 50, site + "/a", true, s.Brand.ToUpperInvariant(), "NIGHT EDP"),
            new FeedRow(null, null, 1500, null, site + "/b", true, s.Brand, "Night"),
            new FeedRow(null, null, 1500, 50, site + "/c", true, "Some Other House", "Night"));
        Assert.Equal((1, 1, 0, 2), (run.MatchedByName, run.Updated, run.Queued, run.Unmatched));
        Assert.Equal(s.Night, (await db.Offers.AsNoTracking().SingleAsync(o => o.SellerId == seller.Id)).VariantId);
        Assert.Empty(await db.MatchCandidates.Where(c => c.SellerId == seller.Id).ToListAsync());
    }

    [Fact]
    public async Task Close_names_are_queued_for_a_human_never_linked_and_not_queued_twice()
    {
        using var scope = api.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<CatalogDb>();
        var s = await SeedAsync(db);
        var (seller, feed) = await NewShopAsync(db);
        FeedRow Row(string name) => new(null, null, 1500, 50, seller.SiteUrl + "/x", true, s.Brand, name);

        // Wrong concentration for the only variant, and a name that fits two variants.
        var run = await Run(scope.ServiceProvider, db, feed, seller, Row("Night EDT"), Row("Day"));
        Assert.Equal((0, 0, 2), (run.MatchedByName, run.Updated, run.Queued));
        Assert.Empty(await db.Offers.Where(o => o.SellerId == seller.Id).ToListAsync());
        var queued = await db.MatchCandidates.AsNoTracking().Where(c => c.SellerId == seller.Id).ToListAsync();
        Assert.All(queued, c => Assert.Equal("pending", c.Status));
        Assert.Equal(2, FeedMatching.FromJson(queued.Single(c => c.FeedName == "Day").Candidates).Count);

        var again = await Run(scope.ServiceProvider, db, feed, seller, Row("Night EDT"), Row("Day"));
        Assert.Equal((0, 2), (again.Queued, again.Unmatched));
        Assert.Equal(2, await db.MatchCandidates.CountAsync(c => c.SellerId == seller.Id));
    }

    [Fact]
    public async Task A_confirmed_row_links_on_the_next_run_a_rejected_one_stays_out_and_a_changed_name_comes_back()
    {
        using var scope = api.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<CatalogDb>();
        var admin = scope.ServiceProvider.GetRequiredService<ISellerAdmin>();
        var s = await SeedAsync(db);
        var (seller, feed) = await NewShopAsync(db);
        var adminId = Guid.NewGuid();
        FeedRow Row(string name) => new(null, null, 1500, 50, seller.SiteUrl + "/x", true, s.Brand, name);

        await Run(scope.ServiceProvider, db, feed, seller, Row("Night EDT"), Row("Day"));
        var rows = await admin.ListMatchesAsync("pending", seller.Id, CancellationToken.None);
        var night = rows.Single(r => r.FeedName == "Night EDT");
        var day = rows.Single(r => r.FeedName == "Day");

        Assert.Equal(MatchOutcome.Invalid, await admin.ConfirmMatchAsync(night.Id, s.DayEdp, adminId, CancellationToken.None)); // not one of its candidates
        Assert.Equal(MatchOutcome.NotFound, await admin.ConfirmMatchAsync(Guid.NewGuid(), s.Night, adminId, CancellationToken.None));
        Assert.Equal(MatchOutcome.Ok, await admin.ConfirmMatchAsync(night.Id, s.Night, adminId, CancellationToken.None));
        Assert.Equal(MatchOutcome.Conflict, await admin.ConfirmMatchAsync(night.Id, s.Night, adminId, CancellationToken.None));
        Assert.Equal(MatchOutcome.Ok, await admin.RejectMatchAsync(day.Id, adminId, CancellationToken.None));

        var next = await Run(scope.ServiceProvider, db, feed, seller, Row("Night EDT"), Row("Day"));
        Assert.Equal((1, 1, 0), (next.MatchedByName, next.Updated, next.Queued));
        Assert.Equal(s.Night, (await db.Offers.AsNoTracking().SingleAsync(o => o.SellerId == seller.Id)).VariantId);
        Assert.Empty(await admin.ListMatchesAsync("pending", seller.Id, CancellationToken.None)); // the rejected row is remembered

        var changed = await Run(scope.ServiceProvider, db, feed, seller, Row("Night EDT"), Row("Day Intense"));
        Assert.Equal(1, changed.Queued);
        Assert.Equal(MatchOutcome.Ok, await admin.ReopenMatchAsync(day.Id, CancellationToken.None));

        // Revoking the rule removes the offer it made and the row is not asked again by itself.
        var rule = (await admin.ListFeedMatchesAsync(CancellationToken.None)).Single(r => r.SellerId == seller.Id);
        Assert.True(await admin.RevokeFeedMatchAsync(rule.Id, CancellationToken.None));
        Assert.False(await admin.RevokeFeedMatchAsync(rule.Id, CancellationToken.None));
        Assert.Empty(await db.Offers.Where(o => o.SellerId == seller.Id).ToListAsync());
        Assert.Equal("rejected", (await db.MatchCandidates.AsNoTracking().SingleAsync(c => c.Id == night.Id)).Status);
    }

    [Fact]
    public async Task The_queue_has_a_cap_per_shop_and_hostile_text_is_just_unmatched()
    {
        using var scope = api.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<CatalogDb>();
        var s = await SeedAsync(db);
        var (seller, feed) = await NewShopAsync(db);
        var now = DateTimeOffset.UtcNow;
        db.MatchCandidates.AddRange(Enumerable.Range(0, FeedMatching.PendingCap).Select(i => new MatchCandidate
        {
            Id = Guid.NewGuid(), SellerId = seller.Id, RowKey = "k" + i, FeedBrand = "b", FeedName = "n", Url = seller.SiteUrl + "/p", CreatedAt = now, LastSeenAt = now,
        }));
        await db.SaveChangesAsync();

        var run = await Run(scope.ServiceProvider, db, feed, seller,
            new FeedRow(null, null, 1500, 50, seller.SiteUrl + "/x", true, s.Brand, "Night EDT"),
            new FeedRow(null, null, 1500, 50, seller.SiteUrl + "/y", true, "'; DROP TABLE offers; --", "' OR 1=1 --"),
            new FeedRow(null, null, 1500, 50, seller.SiteUrl + "/z", true, "<img src=x onerror=alert(1)>", "Night"));
        Assert.Equal((0, 3), (run.Queued, run.Unmatched));
        Assert.Equal(FeedMatching.PendingCap, await db.MatchCandidates.CountAsync(c => c.SellerId == seller.Id));
        Assert.True(await db.Variants.AnyAsync()); // the tables are still there
    }
}

public sealed class FeedMatchingAdminTests(AdminFixture api) : IClassFixture<AdminFixture>
{
    private async Task<(TestUser Admin, string Seller, Guid Match, string Night)> QueuedAsync()
    {
        using var scope = api.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<CatalogDb>();
        var now = DateTimeOffset.UtcNow;
        var suffix = string.Concat(Guid.NewGuid().ToString("n")[..8].Select(c => (char)('a' + c % 26)));
        var brandId = "admin-house-" + suffix;
        var fragrance = brandId + "--night";
        db.Brands.Add(new Brand { Id = brandId, Name = "Admin House " + suffix, Status = RecordStatus.Published, CreatedAt = now, UpdatedAt = now });
        db.FragrancesV2.Add(new FragranceV2
        {
            Id = fragrance, BrandId = brandId, Name = "Night", Status = RecordStatus.Published, CreatedAt = now, UpdatedAt = now,
            Variants = [new Variant { Id = fragrance + "--edp", FragranceId = fragrance, Concentration = "EDP" }],
        });
        var sellerId = "shop-" + Guid.NewGuid().ToString("n")[..8];
        var seller = new Seller { Id = sellerId, Name = sellerId, SiteUrl = $"https://{sellerId}.example", SourceType = OfferRules.SourceFeed, CreatedAt = now };
        db.Sellers.Add(seller);
        await db.SaveChangesAsync();
        var feed = new Feed { Id = sellerId, SellerId = sellerId, Url = seller.SiteUrl + "/feed.json", Enabled = true };
        db.Feeds.Add(feed);
        await db.SaveChangesAsync();
        await scope.ServiceProvider.GetRequiredService<FeedImporter>().ApplyAsync(feed, seller,
            [new FeedRow(null, null, 1500, 50, seller.SiteUrl + "/x", true, "Admin House " + suffix, "Night EDT")], CancellationToken.None);
        var match = await db.MatchCandidates.AsNoTracking().SingleAsync(c => c.SellerId == sellerId);
        var admin = await AdminHelpers.MakeAdminAsync(api, await TestUsers.SignedInAsync(api));
        return (admin, sellerId, match.Id, fragrance + "--edp");
    }

    [Fact]
    public async Task Every_new_route_refuses_visitors_and_ordinary_users_and_wrong_passwords()
    {
        var (admin, seller, match, night) = await QueuedAsync();
        var anonymous = TestUsers.NewClient(api);
        var user = await TestUsers.SignedInAsync(api);
        (HttpMethod Method, string Url)[] routes =
        [
            (HttpMethod.Get, "/api/v1/admin/matches"), (HttpMethod.Post, $"/api/v1/admin/matches/{match}/confirm"), (HttpMethod.Post, $"/api/v1/admin/matches/{match}/reject"),
            (HttpMethod.Post, $"/api/v1/admin/matches/{match}/reopen"), (HttpMethod.Get, "/api/v1/admin/feed-matches"), (HttpMethod.Delete, $"/api/v1/admin/feed-matches/{Guid.NewGuid()}"),
            (HttpMethod.Put, $"/api/v1/admin/sellers/{seller}/history"), (HttpMethod.Put, $"/api/v1/admin/sellers/{seller}/note"), (HttpMethod.Get, "/api/v1/admin/fragrances/x/price-points"), (HttpMethod.Post, "/api/v1/admin/offers/points/1/retract"),
        ];
        foreach (var (method, url) in routes)
        {
            HttpRequestMessage Request() => new(method, url) { Content = method == HttpMethod.Get ? null : JsonContent.Create(new { password = "x", variantId = night, keep = true, note = "x" }) };
            Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.SendAsync(Request())).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await user.Client.SendAsync(Request())).StatusCode);
        }

        Assert.Equal(HttpStatusCode.Forbidden, (await AdminHelpers.Post(admin, $"/api/v1/admin/matches/{match}/confirm", new { variantId = night, password = "wrong" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await AdminHelpers.Post(admin, $"/api/v1/admin/matches/{match}/reject", new { password = "wrong" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await admin.Client.PutAsJsonAsync($"/api/v1/admin/sellers/{seller}/history", new { keep = true, password = "wrong" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await admin.Client.PostAsJsonAsync("/api/v1/admin/offers/points/1/retract", new { password = "wrong" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await admin.Client.PutAsJsonAsync($"/api/v1/admin/sellers/{seller}/note", new { note = "x", password = "wrong" })).StatusCode);
        using var revoke = new HttpRequestMessage(HttpMethod.Delete, $"/api/v1/admin/feed-matches/{Guid.NewGuid()}") { Content = JsonContent.Create(new { password = "wrong" }) };
        Assert.Equal(HttpStatusCode.Forbidden, (await admin.Client.SendAsync(revoke)).StatusCode);
    }

    [Fact]
    public async Task An_admin_lists_confirms_revokes_and_every_decision_is_audited()
    {
        var (admin, seller, match, night) = await QueuedAsync();
        var list = await AdminHelpers.Json(await admin.Client.GetAsync($"/api/v1/admin/matches?status=pending&sellerId={seller}"));
        Assert.Equal(1, list.GetArrayLength());
        Assert.Equal(night, list[0].GetProperty("candidates")[0].GetProperty("variantId").GetString());
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.Client.GetAsync("/api/v1/admin/matches?status=bogus")).StatusCode);

        Assert.Equal(HttpStatusCode.BadRequest, (await AdminHelpers.Post(admin, $"/api/v1/admin/matches/{match}/confirm", new { variantId = "not-a-candidate", password = admin.Password })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await AdminHelpers.Post(admin, $"/api/v1/admin/matches/{Guid.NewGuid()}/confirm", new { variantId = night, password = admin.Password })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await AdminHelpers.Post(admin, $"/api/v1/admin/matches/{match}/confirm", new { variantId = night, password = admin.Password })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await AdminHelpers.Post(admin, $"/api/v1/admin/matches/{match}/reject", new { password = admin.Password })).StatusCode);

        var rules = await AdminHelpers.Json(await admin.Client.GetAsync("/api/v1/admin/feed-matches"));
        var rule = rules.EnumerateArray().Single(r => r.GetProperty("sellerId").GetString() == seller).GetProperty("id").GetGuid();
        using var revoke = new HttpRequestMessage(HttpMethod.Delete, $"/api/v1/admin/feed-matches/{rule}") { Content = JsonContent.Create(new { password = admin.Password }) };
        Assert.Equal(HttpStatusCode.NoContent, (await admin.Client.SendAsync(revoke)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await AdminHelpers.Post(admin, $"/api/v1/admin/matches/{match}/reopen", new { password = admin.Password })).StatusCode);

        var audit = (await AdminHelpers.Json(await admin.Client.GetAsync("/api/v1/admin/audit"))).ToString();
        Assert.Contains("match.confirm", audit);
        Assert.Contains("match.revoke", audit);
        Assert.Contains("match.reopen", audit);
    }

    [Fact]
    public async Task The_history_switch_needs_a_saved_note_and_stopping_deletes_the_points()
    {
        var (admin, seller, _, night) = await QueuedAsync();
        // The shop has no note yet, so there is no written answer on record.
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.Client.PutAsJsonAsync($"/api/v1/admin/sellers/{seller}/history", new { keep = true, password = admin.Password })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.Client.PutAsJsonAsync($"/api/v1/admin/sellers/{seller}/history", new { password = admin.Password })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.Client.PutAsJsonAsync("/api/v1/admin/sellers/no-such/history", new { keep = false, password = admin.Password })).StatusCode);

        using (var scope = api.Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<CatalogDb>();
            await db.Sellers.Where(s => s.Id == seller).ExecuteUpdateAsync(s => s.SetProperty(x => x.Note, "Written answer from the shop: see docs/INTEGRATIONS.md"));
        }

        Assert.Equal(HttpStatusCode.NoContent, (await admin.Client.PutAsJsonAsync($"/api/v1/admin/sellers/{seller}/history", new { keep = true, password = admin.Password })).StatusCode);
        var save = await admin.Client.PutAsJsonAsync("/api/v1/admin/offers", new { variantId = night, sellerId = seller, url = $"https://{seller}.example/p", price = 2000, sizeMl = 50 });
        Assert.Equal(HttpStatusCode.OK, save.StatusCode);
        var fragrance = night[..night.LastIndexOf("--", StringComparison.Ordinal)];
        var points = await AdminHelpers.Json(await admin.Client.GetAsync($"/api/v1/admin/fragrances/{fragrance}/price-points"));
        Assert.Equal(1, points.GetArrayLength());
        Assert.Equal("admin", points[0].GetProperty("source").GetString());

        var pointId = points[0].GetProperty("id").GetInt64();
        Assert.Equal(HttpStatusCode.NoContent, (await admin.Client.PostAsJsonAsync($"/api/v1/admin/offers/points/{pointId}/retract", new { password = admin.Password })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.Client.PostAsJsonAsync("/api/v1/admin/offers/points/999999999/retract", new { password = admin.Password })).StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await admin.Client.PutAsJsonAsync($"/api/v1/admin/sellers/{seller}/history", new { keep = false, password = admin.Password })).StatusCode);
        Assert.Equal(0, (await AdminHelpers.Json(await admin.Client.GetAsync($"/api/v1/admin/fragrances/{fragrance}/price-points"))).GetArrayLength());
        var audit = (await AdminHelpers.Json(await admin.Client.GetAsync("/api/v1/admin/audit"))).ToString();
        Assert.Contains("seller.history", audit);
        Assert.Contains("price_point.retract", audit);
    }

    [Fact]
    public async Task The_permission_note_can_be_edited_with_the_password_and_history_stays_off_until_it_exists()
    {
        var (admin, seller, _, _) = await QueuedAsync();
        var url = $"/api/v1/admin/sellers/{seller}/note";
        Assert.Equal(HttpStatusCode.NotFound, (await admin.Client.PutAsJsonAsync("/api/v1/admin/sellers/no-such/note", new { note = "x", password = admin.Password })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.Client.PutAsJsonAsync(url, new { note = new string('a', 301), password = admin.Password })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.Client.PutAsJsonAsync(url, new { note = "bad\u0007note", password = admin.Password })).StatusCode);

        // No note yet: history cannot be switched on.
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.Client.PutAsJsonAsync($"/api/v1/admin/sellers/{seller}/history", new { keep = true, password = admin.Password })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await admin.Client.PutAsJsonAsync(url, new { note = "  Written yes, see docs/INTEGRATIONS.md  ", password = admin.Password })).StatusCode);
        var row = (await AdminHelpers.Json(await admin.Client.GetAsync("/api/v1/admin/sellers"))).EnumerateArray().Single(r => r.GetProperty("id").GetString() == seller);
        Assert.Equal("Written yes, see docs/INTEGRATIONS.md", row.GetProperty("note").GetString());
        Assert.False(row.GetProperty("keepHistory").GetBoolean()); // saving a note never switches history on
        Assert.Equal(HttpStatusCode.NoContent, (await admin.Client.PutAsJsonAsync($"/api/v1/admin/sellers/{seller}/history", new { keep = true, password = admin.Password })).StatusCode);

        // The note cannot be removed while history is kept; stop history first.
        Assert.Equal(HttpStatusCode.Conflict, (await admin.Client.PutAsJsonAsync(url, new { note = "", password = admin.Password })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await admin.Client.PutAsJsonAsync(url, new { note = "Written yes, new thread", password = admin.Password })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await admin.Client.PutAsJsonAsync($"/api/v1/admin/sellers/{seller}/history", new { keep = false, password = admin.Password })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await admin.Client.PutAsJsonAsync(url, new { password = admin.Password })).StatusCode);
        row = (await AdminHelpers.Json(await admin.Client.GetAsync("/api/v1/admin/sellers"))).EnumerateArray().Single(r => r.GetProperty("id").GetString() == seller);
        Assert.Equal(JsonValueKind.Null, row.GetProperty("note").ValueKind);

        var audit = (await AdminHelpers.Json(await admin.Client.GetAsync("/api/v1/admin/audit"))).ToString();
        Assert.Contains("seller.note", audit);
        Assert.DoesNotContain("new thread", audit);
    }
}
