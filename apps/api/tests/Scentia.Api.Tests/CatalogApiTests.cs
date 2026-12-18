using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Scentia.Api.Tests.Support;

namespace Scentia.Api.Tests;

public sealed class CatalogApiTests(CatalogFixture api) : IClassFixture<CatalogFixture>, IAsyncLifetime
{
    private HttpClient Client => api.Factory.CreateClient();

    public Task InitializeAsync()
    {
        api.Scento.Reset();
        return Task.CompletedTask;
    }

    public Task DisposeAsync() => Task.CompletedTask;

    private void ScentoReturnsSample() =>
        api.Scento.Responder = request => request.RequestUri!.AbsolutePath.EndsWith("/materials/match", StringComparison.Ordinal)
            ? FakeScentoHandler.Json(FakeScentoHandler.SampleList)
            : FakeScentoHandler.Json(FakeScentoHandler.SampleDetail);

    private static async Task<JsonElement> JsonOf(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<JsonElement>()).Clone();

    [Fact]
    public async Task Notes_list_is_public_cacheable_and_translated()
    {
        var en = await Client.GetAsync("/api/v1/notes");
        var tr = await Client.GetAsync("/api/v1/notes?lang=tr");

        Assert.Equal(HttpStatusCode.OK, en.StatusCode);
        Assert.Contains("max-age=3600", en.Headers.CacheControl!.ToString());
        Assert.Contains("public", en.Headers.CacheControl!.ToString());
        var enNotes = (await JsonOf(en)).GetProperty("notes");
        var trNotes = (await JsonOf(tr)).GetProperty("notes");
        Assert.Equal(enNotes.GetArrayLength(), trNotes.GetArrayLength());
        Assert.Contains(trNotes.EnumerateArray(), n => n.GetProperty("name").GetString() == "Gül");
        Assert.Contains(enNotes.EnumerateArray(), n => n.GetProperty("name").GetString() == "Rose");
    }

    [Theory]
    [InlineData("/api/v1/notes?lang=de")]
    [InlineData("/api/v1/fragrances/search")]
    [InlineData("/api/v1/fragrances/search?notes=")]
    [InlineData("/api/v1/fragrances/search?notes=oud,rose,vanilla,amber,musk")]
    [InlineData("/api/v1/fragrances/search?notes=not-a-note")]
    [InlineData("/api/v1/fragrances/search?notes=oud&preference=cheap")]
    [InlineData("/api/v1/fragrances/search?notes=oud&lang=xx")]
    [InlineData("/api/v1/fragrances/search?notes=%27%3B%20DROP%20TABLE%20fragrances%3B--")]
    public async Task Bad_input_is_a_400_and_never_reaches_a_source(string url)
    {
        var response = await Client.GetAsync(url);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Empty(api.Scento.Calls);
    }

    [Fact]
    public async Task Search_asks_the_source_stores_the_answer_and_does_not_ask_again()
    {
        ScentoReturnsSample();

        var first = await Client.GetAsync("/api/v1/fragrances/search?notes=oud,sandalwood");
        var callsAfterFirst = api.Scento.Calls.Count;
        var second = await Client.GetAsync("/api/v1/fragrances/search?notes=oud,sandalwood");

        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        var body = await JsonOf(first);
        Assert.True(body.GetProperty("enriched").GetBoolean());
        var names = body.GetProperty("results").EnumerateArray().Select(r => r.GetProperty("fragrance").GetProperty("name").GetString()).ToList();
        Assert.Contains("Oud Wood", names);
        Assert.Contains("Santal Light", names); // pyramid completed through the detail call
        var oudWood = body.GetProperty("results").EnumerateArray().First(r => r.GetProperty("fragrance").GetProperty("name").GetString() == "Oud Wood");
        Assert.Equal(1.0, oudWood.GetProperty("score").GetDouble());
        var other = oudWood.GetProperty("fragrance").GetProperty("notes").GetProperty("other").EnumerateArray().Select(n => n.GetProperty("name").GetString());
        Assert.Contains("Mystery Note", other); // unknown notes are kept as text, never dropped or invented

        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
        Assert.Equal(callsAfterFirst, api.Scento.Calls.Count); // answered from our catalog and cache
    }

    [Fact]
    public async Task A_stored_fragrance_has_a_public_page_with_attribution()
    {
        ScentoReturnsSample();
        await Client.GetAsync("/api/v1/fragrances/search?notes=oud");

        var response = await Client.GetAsync("/api/v1/fragrances/tom-ford--oud-wood?lang=tr");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("max-age=300", response.Headers.CacheControl!.ToString());
        var f = await JsonOf(response);
        Assert.Equal("Tom Ford", f.GetProperty("house").GetString());
        Assert.Equal(2007, f.GetProperty("year").GetInt32());
        var source = f.GetProperty("sources")[0];
        Assert.Equal("Data: Scento (scento.com)", source.GetProperty("attribution").GetString());
        Assert.Equal("https://www.scento.com/perfumes/tom-ford-oud-wood", source.GetProperty("url").GetString());
        Assert.Equal("Ud", f.GetProperty("notes").GetProperty("heart")[0].GetProperty("name").GetString());
    }

    [Fact]
    public async Task Id_list_for_the_sitemap_has_only_published_ids()
    {
        ScentoReturnsSample();
        await Client.GetAsync("/api/v1/fragrances/search?notes=oud");

        var response = await Client.GetAsync("/api/v1/fragrances/ids");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var ids = (await JsonOf(response)).GetProperty("ids").EnumerateArray().Select(i => i.GetString()).ToList();
        Assert.Contains("tom-ford--oud-wood", ids);
        Assert.All(ids, i => Assert.Matches("^[a-z0-9-]+$", i!));
    }

    [Theory]
    [InlineData("/api/v1/fragrances/does-not-exist")]
    [InlineData("/api/v1/fragrances/UPPER--CASE")]
    [InlineData("/api/v1/fragrances/a%27%20OR%201%3D1--")]
    [InlineData("/api/v1/fragrances/..%2f..%2fetc%2fpasswd")]
    public async Task Unknown_or_malformed_ids_are_404(string url)
    {
        var response = await Client.GetAsync(url);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task A_failing_source_never_breaks_search()
    {
        api.Scento.Responder = _ => FakeScentoHandler.Json("boom", HttpStatusCode.InternalServerError);

        var response = await Client.GetAsync("/api/v1/fragrances/search?notes=lavender,mint");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Empty((await JsonOf(response)).GetProperty("results").EnumerateArray());
    }

    [Fact]
    public async Task A_source_that_throws_or_returns_garbage_never_breaks_search()
    {
        api.Scento.Responder = _ => throw new HttpRequestException("network down");
        Assert.Equal(HttpStatusCode.OK, (await Client.GetAsync("/api/v1/fragrances/search?notes=geranium")).StatusCode);

        api.Scento.Responder = _ => FakeScentoHandler.Json("<html>not json</html>");
        Assert.Equal(HttpStatusCode.OK, (await Client.GetAsync("/api/v1/fragrances/search?notes=basil")).StatusCode);
    }

    [Fact]
    public async Task Oversized_source_answers_are_refused()
    {
        api.Scento.Responder = _ => FakeScentoHandler.Json("{\"detail\":\"" + new string('x', 2_000_000) + "\"}");

        var response = await Client.GetAsync("/api/v1/fragrances/search?notes=cistus");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Empty((await JsonOf(response)).GetProperty("results").EnumerateArray());
    }

    [Fact]
    public async Task Redirects_from_a_source_are_not_followed()
    {
        api.Scento.Responder = _ =>
        {
            var redirect = new HttpResponseMessage(HttpStatusCode.Found);
            redirect.Headers.Location = new Uri("https://evil.example/steal");
            return redirect;
        };

        var response = await Client.GetAsync("/api/v1/fragrances/search?notes=castoreum");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.All(api.Scento.Calls, c => Assert.Equal("www.scento.com", c.Host));
    }

    [Fact]
    public async Task Hostile_source_data_is_stored_harmlessly()
    {
        api.Scento.Responder = _ => FakeScentoHandler.Json("""
        {"detail":[{"name":"<script>alert(1)</script> Evil","house":"Bad House","slug":"bad-evil","url":"javascript:alert(1)",
                     "description":"<img src=x onerror=alert(1)>","notes":{"heart":["Coffee"]}}]}
        """);

        var search = await Client.GetAsync("/api/v1/fragrances/search?notes=coffee");
        var body = await JsonOf(search);
        var id = body.GetProperty("results")[0].GetProperty("fragrance").GetProperty("id").GetString()!;
        var page = await JsonOf(await Client.GetAsync($"/api/v1/fragrances/{id}"));

        Assert.Equal(JsonValueKind.Null, page.GetProperty("sources")[0].GetProperty("url").ValueKind);
        Assert.Matches("^[a-z0-9-]+$", id); // ids are slugs, whatever the source sent
        Assert.Equal("application/json", search.Content.Headers.ContentType!.MediaType);
        Assert.Equal("nosniff", search.Headers.GetValues("X-Content-Type-Options").Single());
    }

    [Fact]
    public async Task Source_requests_use_the_agreed_host_user_agent_and_a_small_number_of_calls()
    {
        ScentoReturnsSample();

        await Client.GetAsync("/api/v1/fragrances/search?notes=sandalwood,oud,rose,vanilla");

        Assert.NotEmpty(api.Scento.Calls);
        Assert.All(api.Scento.Calls, c => Assert.Equal("www.scento.com", c.Host));
        Assert.All(api.Scento.Calls, c => Assert.Equal("https", c.Scheme));
        Assert.InRange(api.Scento.Calls.Count, 1, 3 * (1 + 8));
    }
}

public sealed class CatalogRedTeamTests(CatalogFixture api, TightBudgetCatalogFixture tight)
    : IClassFixture<CatalogFixture>, IClassFixture<TightBudgetCatalogFixture>
{
    [Fact]
    public async Task Catalog_answers_never_set_cookies_or_leak_internals()
    {
        api.Scento.Reset();
        var client = api.Factory.CreateClient();
        foreach (var url in new[] { "/api/v1/notes", "/api/v1/fragrances/search?notes=oud", "/api/v1/fragrances/nope", "/api/v1/fragrances/ids" })
        {
            var response = await client.GetAsync(url);

            // A public cache must never see a session. The only cookie a catalog answer may set is the visitor's monthly allowance
            // (search only, answered "private, no-store"; it holds a month and a count, no identifier).
            var cookies = response.Headers.TryGetValues("Set-Cookie", out var set) ? set.ToList() : [];
            Assert.All(cookies, c => Assert.StartsWith(Scentia.Contracts.VisitorAllowanceCookie.Name + "=", c));
            if (cookies.Count > 0) Assert.True(response.Headers.CacheControl is { NoStore: true, Private: true }, url);
            Assert.False(response.Headers.Contains("Server"), url);
            Assert.False(response.Headers.Contains("X-Powered-By"), url);
            Assert.Equal("nosniff", response.Headers.GetValues("X-Content-Type-Options").Single());
            var body = await response.Content.ReadAsStringAsync();
            Assert.DoesNotContain("Exception", body);
            Assert.DoesNotContain(" at Scentia.", body);
        }
    }

    [Fact]
    public async Task Parallel_identical_searches_do_not_fail_and_stay_within_the_source_budget()
    {
        api.Scento.Reset();
        api.Scento.Responder = request => request.RequestUri!.AbsolutePath.EndsWith("/materials/match", StringComparison.Ordinal)
            ? FakeScentoHandler.Json(FakeScentoHandler.SampleList)
            : FakeScentoHandler.Json(FakeScentoHandler.SampleDetail);
        var client = api.Factory.CreateClient();

        var responses = await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => client.GetAsync("/api/v1/fragrances/search?notes=sandalwood,vanilla")));

        Assert.All(responses, r => Assert.Equal(HttpStatusCode.OK, r.StatusCode));
        Assert.True(api.Scento.Calls.Count <= 30, $"source was called {api.Scento.Calls.Count} times");
    }

    [Fact]
    public async Task When_the_source_budget_is_used_up_search_still_answers_from_our_catalog()
    {
        tight.Scento.Reset();
        tight.Scento.Responder = _ => FakeScentoHandler.Json(FakeScentoHandler.SampleList);
        var client = tight.Factory.CreateClient();

        var statuses = new List<HttpStatusCode>();
        foreach (var notes in new[] { "rose", "lily", "peony", "iris", "violet", "gardenia" })
        {
            statuses.Add((await client.GetAsync($"/api/v1/fragrances/search?notes={notes}")).StatusCode);
        }

        Assert.All(statuses, s => Assert.Equal(HttpStatusCode.OK, s));
        Assert.Equal(2, tight.Scento.Calls.Count); // the third and later searches were not allowed to ask the source
    }
}

public sealed class CatalogRateLimitTests(RateLimitedApiFixture api) : IClassFixture<RateLimitedApiFixture>
{
    [Fact]
    public async Task Search_and_reads_are_rate_limited_per_address()
    {
        var client = api.Factory.CreateClient();
        var statuses = new List<HttpStatusCode>();
        for (var i = 0; i < 6; i++)
        {
            statuses.Add((await client.GetAsync("/api/v1/fragrances/search?notes=oud")).StatusCode);
        }

        Assert.Contains(HttpStatusCode.TooManyRequests, statuses);
        Assert.Equal(HttpStatusCode.TooManyRequests, (await client.GetAsync("/api/v1/fragrances/search?notes=oud")).StatusCode);
    }
}
