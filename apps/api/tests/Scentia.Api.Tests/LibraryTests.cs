using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Scentia.Api.Tests.Support;
using Scentia.Contracts;
using Scentia.Library.Infrastructure;

namespace Scentia.Api.Tests;

public sealed class LibraryFavoritesTests(LibraryFixture api) : IClassFixture<LibraryFixture>
{
    private static async Task<JsonElement> Json(HttpResponseMessage r) => (await r.Content.ReadFromJsonAsync<JsonElement>()).Clone();

    [Fact]
    public async Task Favorites_need_a_signed_in_user()
    {
        var anonymous = api.Factory.CreateClient();
        foreach (var (method, url) in new[] { (HttpMethod.Get, "/api/v1/me/favorites"), (HttpMethod.Put, "/api/v1/me/favorites/x--y"), (HttpMethod.Get, "/api/v1/me/history"), (HttpMethod.Get, "/api/v1/me/usage"), (HttpMethod.Get, "/api/v1/me/export") })
        {
            var response = await anonymous.SendAsync(new HttpRequestMessage(method, url) { Headers = { { "Origin", "https://app.test" } } });
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        }
    }

    [Fact]
    public async Task A_user_saves_lists_and_removes_favorites_and_the_plan_limit_holds()
    {
        var user = await TestUsers.SignedInAsync(api);
        var a = await TestUsers.SeedFragranceAsync(api, "Alpha", "House One");
        var b = await TestUsers.SeedFragranceAsync(api, "Beta", "House One");
        var c = await TestUsers.SeedFragranceAsync(api, "Gamma", "House One");

        Assert.Equal(HttpStatusCode.NoContent, (await user.Client.PutAsync($"/api/v1/me/favorites/{a}", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await user.Client.PutAsync($"/api/v1/me/favorites/{a}", null)).StatusCode); // idempotent
        Assert.Equal(HttpStatusCode.NoContent, (await user.Client.PutAsync($"/api/v1/me/favorites/{b}", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await user.Client.PutAsync($"/api/v1/me/favorites/{c}", null)).StatusCode); // limit 2

        var list = await Json(await user.Client.GetAsync("/api/v1/me/favorites"));
        Assert.Equal(2, list.GetProperty("items").GetArrayLength());
        Assert.Equal(2, list.GetProperty("limit").GetInt32());
        Assert.Contains(list.GetProperty("items").EnumerateArray(), i => i.GetProperty("name").GetString() == "Alpha");

        Assert.Equal(HttpStatusCode.NoContent, (await user.Client.DeleteAsync($"/api/v1/me/favorites/{a}")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await user.Client.PutAsync($"/api/v1/me/favorites/{c}", null)).StatusCode); // room again
    }

    [Theory]
    [InlineData("does-not-exist--nope")]
    [InlineData("UPPER--CASE")]
    [InlineData("a%27%20OR%201%3D1--")]
    public async Task Saving_an_unknown_or_malformed_fragrance_is_a_404(string id)
    {
        var user = await TestUsers.SignedInAsync(api);

        Assert.Equal(HttpStatusCode.NotFound, (await user.Client.PutAsync($"/api/v1/me/favorites/{id}", null)).StatusCode);
    }

    [Fact]
    public async Task Parallel_saves_cannot_push_a_user_over_the_favorites_limit()
    {
        var user = await TestUsers.SignedInAsync(api);
        var ids = new List<string>();
        for (var i = 0; i < 6; i++) ids.Add(await TestUsers.SeedFragranceAsync(api, $"Race {i}", "Race House"));

        var results = await Task.WhenAll(ids.Select(id => user.Client.PutAsync($"/api/v1/me/favorites/{id}", null)));

        Assert.Equal(2, results.Count(r => r.StatusCode == HttpStatusCode.NoContent));
        Assert.Equal(4, results.Count(r => r.StatusCode == HttpStatusCode.Conflict));
        Assert.Equal(2, (await Json(await user.Client.GetAsync("/api/v1/me/favorites"))).GetProperty("items").GetArrayLength());
    }

    // RT-L1: user B must not see or change user A's data, even knowing the ids.
    [Fact]
    public async Task RT_L1_users_cannot_see_or_change_each_others_favorites_and_history()
    {
        var alice = await TestUsers.SignedInAsync(api);
        var bob = await TestUsers.SignedInAsync(api);
        var f = await TestUsers.SeedFragranceAsync(api, "Private Pick", "Alice House");
        await alice.Client.PutAsync($"/api/v1/me/favorites/{f}", null);
        await alice.Client.GetAsync("/api/v1/fragrances/search?notes=oud");
        var history = await Json(await alice.Client.GetAsync("/api/v1/me/history"));
        var entryId = history.GetProperty("items")[0].GetProperty("id").GetString();

        Assert.Empty((await Json(await bob.Client.GetAsync("/api/v1/me/favorites"))).GetProperty("items").EnumerateArray());
        Assert.Empty((await Json(await bob.Client.GetAsync("/api/v1/me/history"))).GetProperty("items").EnumerateArray());
        Assert.Equal(HttpStatusCode.NoContent, (await bob.Client.DeleteAsync($"/api/v1/me/favorites/{f}")).StatusCode); // nothing of his to delete
        Assert.Equal(HttpStatusCode.NotFound, (await bob.Client.DeleteAsync($"/api/v1/me/history/{entryId}")).StatusCode);
        await bob.Client.DeleteAsync("/api/v1/me/history"); // clears only Bob's

        Assert.Single((await Json(await alice.Client.GetAsync("/api/v1/me/favorites"))).GetProperty("items").EnumerateArray());
        Assert.Single((await Json(await alice.Client.GetAsync("/api/v1/me/history"))).GetProperty("items").EnumerateArray());
    }

    [Fact]
    public async Task Export_contains_the_users_data_and_no_secrets_and_deletion_erases_everything()
    {
        var user = await TestUsers.SignedInAsync(api);
        var other = await TestUsers.SignedInAsync(api);
        var f = await TestUsers.SeedFragranceAsync(api, "Exported", "Export House");
        await user.Client.PutAsync($"/api/v1/me/favorites/{f}", null);
        await user.Client.GetAsync("/api/v1/fragrances/search?notes=oud");
        await other.Client.PutAsync($"/api/v1/me/favorites/{f}", null);

        var export = await user.Client.GetAsync("/api/v1/me/export");

        Assert.Equal(HttpStatusCode.OK, export.StatusCode);
        Assert.Contains("attachment", export.Content.Headers.ContentDisposition!.ToString());
        Assert.Contains("no-store", export.Headers.CacheControl!.ToString());
        var text = await export.Content.ReadAsStringAsync();
        Assert.DoesNotContain("PasswordHash", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(TestUsers.Password, text);
        Assert.DoesNotContain(other.Email, text);
        var json = JsonDocument.Parse(text).RootElement;
        Assert.Equal(user.Email, json.GetProperty("account").GetProperty("profile").GetProperty("email").GetString());
        Assert.Equal(f, json.GetProperty("library").GetProperty("favorites")[0].GetProperty("fragranceId").GetString());
        Assert.Equal(1, json.GetProperty("library").GetProperty("searchHistory").GetArrayLength());

        var delete = await user.Client.SendAsync(new HttpRequestMessage(HttpMethod.Delete, "/api/v1/me") { Content = JsonContent.Create(new { password = user.Password }) });
        Assert.Equal(HttpStatusCode.NoContent, delete.StatusCode);

        await using var scope = api.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LibraryDb>();
        Assert.Empty(db.Favorites.Where(x => x.UserId == user.Id));
        Assert.Empty(db.SearchHistory.Where(x => x.UserId == user.Id));
        Assert.Empty(db.UsageCounters.Where(x => x.UserId == user.Id));
        Assert.Single(db.Favorites.Where(x => x.UserId == other.Id)); // someone else's data is untouched
    }

    [Fact]
    public async Task A_wrong_password_deletes_nothing()
    {
        var user = await TestUsers.SignedInAsync(api);
        var f = await TestUsers.SeedFragranceAsync(api, "Stays", "Stay House");
        await user.Client.PutAsync($"/api/v1/me/favorites/{f}", null);

        var delete = await user.Client.SendAsync(new HttpRequestMessage(HttpMethod.Delete, "/api/v1/me") { Content = JsonContent.Create(new { password = "not the password at all" }) });

        Assert.Equal(HttpStatusCode.Forbidden, delete.StatusCode);
        Assert.Single((await Json(await user.Client.GetAsync("/api/v1/me/favorites"))).GetProperty("items").EnumerateArray());
    }
}

public sealed class LibraryQuotaTests(LibraryFixture api) : IClassFixture<LibraryFixture>
{
    private static async Task<JsonElement> Json(HttpResponseMessage r) => (await r.Content.ReadFromJsonAsync<JsonElement>()).Clone();

    [Fact]
    public async Task Searches_are_counted_per_user_and_the_daily_limit_answers_429_with_the_reason()
    {
        var user = await TestUsers.SignedInAsync(api);
        var remaining = new List<int>();
        for (var i = 0; i < 3; i++)
        {
            var ok = await user.Client.GetAsync("/api/v1/fragrances/search?notes=oud");
            Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
            Assert.Contains("no-store", ok.Headers.CacheControl!.ToString()); // personal answer: never cached by others
            remaining.Add((await Json(ok)).GetProperty("quota").GetProperty("remainingToday").GetInt32());
        }

        var blocked = await user.Client.GetAsync("/api/v1/fragrances/search?notes=oud");

        Assert.Equal([2, 1, 0], remaining);
        Assert.Equal(HttpStatusCode.TooManyRequests, blocked.StatusCode);
        var problem = await Json(blocked);
        Assert.Equal("daily", problem.GetProperty("reason").GetString());
        Assert.True(problem.GetProperty("resetsAt").GetDateTimeOffset() > DateTimeOffset.UtcNow);
        var usage = await Json(await user.Client.GetAsync("/api/v1/me/usage"));
        Assert.Equal(3, usage.GetProperty("usedToday").GetInt32());
        Assert.Equal("free", usage.GetProperty("plan").GetString());
    }

    [Fact]
    public async Task Invalid_searches_are_not_counted()
    {
        var user = await TestUsers.SignedInAsync(api);

        for (var i = 0; i < 5; i++) await user.Client.GetAsync("/api/v1/fragrances/search?notes=not-a-note");

        Assert.Equal(0, (await Json(await user.Client.GetAsync("/api/v1/me/usage"))).GetProperty("usedToday").GetInt32());
    }

    [Fact]
    public async Task Parallel_searches_cannot_go_over_the_daily_limit()
    {
        var user = await TestUsers.SignedInAsync(api);

        var results = await Task.WhenAll(Enumerable.Range(0, 30).Select(_ => user.Client.GetAsync("/api/v1/fragrances/search?notes=oud")));

        Assert.Equal(3, results.Count(r => r.StatusCode == HttpStatusCode.OK));
        Assert.Equal(27, results.Count(r => r.StatusCode == HttpStatusCode.TooManyRequests));
        Assert.Equal(3, (await Json(await user.Client.GetAsync("/api/v1/me/usage"))).GetProperty("usedToday").GetInt32());
    }

    [Fact]
    public async Task A_refund_gives_the_search_back()
    {
        var user = await TestUsers.SignedInAsync(api);
        await using var scope = api.Factory.Services.CreateAsyncScope();
        var gate = scope.ServiceProvider.GetRequiredService<ISearchGate>();

        var admission = await gate.AdmitAsync(user.Id, "203.0.113.1", null, CancellationToken.None);
        await gate.RefundAsync(admission, CancellationToken.None);

        Assert.True(admission.Allowed);
        Assert.Equal(0, (await Json(await user.Client.GetAsync("/api/v1/me/usage"))).GetProperty("usedToday").GetInt32());
    }

    [Fact]
    public async Task Users_do_not_share_limits()
    {
        var a = await TestUsers.SignedInAsync(api);
        var b = await TestUsers.SignedInAsync(api);
        for (var i = 0; i < 3; i++) await a.Client.GetAsync("/api/v1/fragrances/search?notes=oud");

        Assert.Equal(HttpStatusCode.TooManyRequests, (await a.Client.GetAsync("/api/v1/fragrances/search?notes=oud")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await b.Client.GetAsync("/api/v1/fragrances/search?notes=oud")).StatusCode);
    }

    [Fact]
    public async Task History_lists_searches_and_can_be_deleted_one_by_one_or_all()
    {
        var user = await TestUsers.SignedInAsync(api);
        var f = await TestUsers.SeedFragranceAsync(api, "Historic", "History House", ["Rose"]);
        await user.Client.GetAsync("/api/v1/fragrances/search?notes=rose&preference=niche");
        await user.Client.GetAsync("/api/v1/fragrances/search?notes=rose,oud");

        var items = (await Json(await user.Client.GetAsync("/api/v1/me/history"))).GetProperty("items");

        Assert.Equal(2, items.GetArrayLength());
        Assert.Equal(["rose", "oud"], items[0].GetProperty("noteIds").EnumerateArray().Select(n => n.GetString()));
        Assert.Contains(items.EnumerateArray().SelectMany(i => i.GetProperty("results").EnumerateArray()), r => r.GetProperty("id").GetString() == f);
        var first = items[0].GetProperty("id").GetString();
        Assert.Equal(HttpStatusCode.NoContent, (await user.Client.DeleteAsync($"/api/v1/me/history/{first}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await user.Client.DeleteAsync($"/api/v1/me/history/{first}")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await user.Client.DeleteAsync("/api/v1/me/history")).StatusCode);
        Assert.Empty((await Json(await user.Client.GetAsync("/api/v1/me/history"))).GetProperty("items").EnumerateArray());
    }
}

public sealed class AnonymousQuotaTests(LibraryFixture api) : IClassFixture<LibraryFixture>
{
    [Fact]
    public async Task Visitors_without_an_account_get_a_small_daily_allowance_and_are_asked_to_register()
    {
        var anonymous = api.Factory.CreateClient();

        var first = await anonymous.GetAsync("/api/v1/fragrances/search?notes=oud");
        var second = await anonymous.GetAsync("/api/v1/fragrances/search?notes=oud");
        var third = await anonymous.GetAsync("/api/v1/fragrances/search?notes=oud");

        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, third.StatusCode);
        var problem = await third.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(problem.GetProperty("anonymous").GetBoolean());
        Assert.Contains("account", problem.GetProperty("title").GetString());
        var ok = await first.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(ok.GetProperty("quota").GetProperty("anonymous").GetBoolean());
        Assert.Equal(1, ok.GetProperty("quota").GetProperty("remainingToday").GetInt32());
    }

    [Fact]
    public async Task Anonymous_usage_stores_only_a_hash_never_the_address()
    {
        var anonymous = api.Factory.CreateClient();
        await anonymous.GetAsync("/api/v1/fragrances/search?notes=oud");

        await using var scope = api.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LibraryDb>();
        var keys = db.AnonymousUsage.Select(a => a.Key).ToList();

        Assert.NotEmpty(keys);
        Assert.All(keys, k => Assert.Matches("^[0-9a-f]{64}$", k));
    }
}

public sealed class MonthlyLimitTests(MonthlyLimitFixture api) : IClassFixture<MonthlyLimitFixture>
{
    [Fact]
    public async Task The_monthly_limit_blocks_with_its_own_reason()
    {
        var user = await TestUsers.SignedInAsync(api);
        await user.Client.GetAsync("/api/v1/fragrances/search?notes=oud");
        await user.Client.GetAsync("/api/v1/fragrances/search?notes=oud");

        var blocked = await user.Client.GetAsync("/api/v1/fragrances/search?notes=oud");

        Assert.Equal(HttpStatusCode.TooManyRequests, blocked.StatusCode);
        var problem = await blocked.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("monthly", problem.GetProperty("reason").GetString());
        var resets = problem.GetProperty("resetsAt").GetDateTimeOffset();
        Assert.Equal(1, resets.Day);
        Assert.True(resets > DateTimeOffset.UtcNow);
    }
}

public sealed class ShortHistoryTests(ShortHistoryFixture api) : IClassFixture<ShortHistoryFixture>
{
    [Fact]
    public async Task Only_the_newest_entries_are_kept()
    {
        var user = await TestUsers.SignedInAsync(api);
        foreach (var n in new[] { "rose", "oud", "vanilla", "musk" })
        {
            await user.Client.GetAsync($"/api/v1/fragrances/search?notes={n}");
        }

        var items = (await user.Client.GetFromJsonAsync<JsonElement>("/api/v1/me/history")).GetProperty("items");

        Assert.Equal(2, items.GetArrayLength());
        Assert.Equal("musk", items[0].GetProperty("noteIds")[0].GetString());
        Assert.Equal("vanilla", items[1].GetProperty("noteIds")[0].GetString());
    }
}

public sealed class LibraryRedTeamTests(LibraryFixture api) : IClassFixture<LibraryFixture>
{
    // RT-L3: a cross-site page cannot change a signed-in user's favorites (the session cookie alone is not enough).
    [Theory]
    [InlineData("https://evil.example")]
    [InlineData("null")]
    public async Task RT_L3_state_changing_library_calls_from_another_origin_are_refused(string origin)
    {
        var user = await TestUsers.SignedInAsync(api);
        var f = await TestUsers.SeedFragranceAsync(api, "Csrf Target", "Csrf House");

        var request = new HttpRequestMessage(HttpMethod.Put, $"/api/v1/me/favorites/{f}");
        request.Headers.Remove("Origin");
        request.Headers.Add("Origin", origin);
        var response = await user.Client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        var list = await user.Client.GetFromJsonAsync<JsonElement>("/api/v1/me/favorites");
        Assert.Empty(list.GetProperty("items").EnumerateArray());
    }

    // RT-L4: a visitor cannot get more free searches by inventing forwarding headers.
    [Fact]
    public async Task RT_L4_forged_forwarding_headers_do_not_reset_the_anonymous_allowance()
    {
        var statuses = new List<HttpStatusCode>();
        for (var i = 0; i < 4; i++)
        {
            var client = api.Factory.CreateClient();
            client.DefaultRequestHeaders.Add("X-Forwarded-For", $"198.51.100.{i + 1}");
            client.DefaultRequestHeaders.Add("X-Real-IP", $"203.0.113.{i + 1}");
            statuses.Add((await client.GetAsync("/api/v1/fragrances/search?notes=oud")).StatusCode);
        }

        Assert.Equal(2, statuses.Count(s => s == HttpStatusCode.OK));
        Assert.Equal(2, statuses.Count(s => s == HttpStatusCode.TooManyRequests));
    }

    [Fact]
    public async Task Personal_answers_are_never_cacheable_by_others()
    {
        var user = await TestUsers.SignedInAsync(api);

        foreach (var url in new[] { "/api/v1/me/favorites", "/api/v1/me/history", "/api/v1/me/usage", "/api/v1/me/export", "/api/v1/me" })
        {
            var response = await user.Client.GetAsync(url);

            Assert.Contains("no-store", response.Headers.CacheControl!.ToString());
            Assert.DoesNotContain("public", response.Headers.CacheControl!.ToString());
        }
    }

    // RT-L5: after the account is deleted, the old session cannot read or write library data.
    [Fact]
    public async Task RT_L5_a_deleted_accounts_session_cannot_touch_the_library()
    {
        var user = await TestUsers.SignedInAsync(api);
        var stolen = TestUsers.NewClient(api);
        await stolen.PostAsJsonAsync("/api/v1/auth/login", new { email = user.Email, password = user.Password });
        await user.Client.SendAsync(new HttpRequestMessage(HttpMethod.Delete, "/api/v1/me") { Content = JsonContent.Create(new { password = user.Password }) });
        var f = await TestUsers.SeedFragranceAsync(api, "After Delete", "Late House");

        Assert.Equal(HttpStatusCode.Unauthorized, (await stolen.GetAsync("/api/v1/me/favorites")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await stolen.PutAsync($"/api/v1/me/favorites/{f}", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await stolen.GetAsync("/api/v1/me/export")).StatusCode);
    }
}
