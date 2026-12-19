using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Scentia.Api.Tests.Support;
using Scentia.Community.Domain;
using Scentia.Community.Infrastructure;

namespace Scentia.Api.Tests;

public sealed class RankingTests(ApiFixture api) : IClassFixture<ApiFixture>
{
    private async Task<string> Seed(string house, int raters, double weighted, double? score, int savers, int e7, int e28)
    {
        var id = await TestUsers.SeedFragranceAsync(api, $"Rank {Guid.NewGuid():N}", house);
        await using var scope = api.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<CommunityDb>();
        db.Scores.Add(new FragranceScore
        {
            FragranceId = id, Raters = raters, RatersWeighted = weighted, Score = score,
            Confidence = ScoreRules.ConfidenceFor(weighted), Savers30d = savers, Events7d = e7, EventsPrev28d = e28, UpdatedAt = DateTimeOffset.UtcNow,
        });
        await db.SaveChangesAsync();
        return id;
    }

    private async Task<JsonElement> Get(string url)
    {
        var response = await TestUsers.NewClient(api).GetAsync(url);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).Clone();
    }

    [Fact]
    public async Task Top_list_orders_by_score_and_leaves_out_thin_data()
    {
        var house = "Topper " + Guid.NewGuid().ToString("N")[..8];
        var slug = house.ToLowerInvariant().Replace(' ', '-');
        var best = await Seed(house, 30, 30, 4.6, 0, 0, 0);
        var good = await Seed(house, 12, 12, 4.1, 0, 0, 0);
        var thin = await Seed(house, 6, 6, 4.9, 0, 0, 0); // only 6 weighted raters: below the 10 needed
        await Seed(house, 40, 0, null, 0, 0, 0); // ratings from accounts that weigh nothing

        var page = await Get($"/api/v1/rankings?kind=top&brand={slug}");
        var ids = page.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("fragranceId").GetString()).ToList();
        Assert.Equal([best, good], ids);
        Assert.DoesNotContain(thin, ids);
        Assert.True(page.GetProperty("enoughData").GetBoolean());
        Assert.Equal(1, page.GetProperty("items")[0].GetProperty("rank").GetInt32());

        // The brand shows up in the filter options of the unfiltered list.
        var all = await Get("/api/v1/rankings?kind=top");
        Assert.Contains(all.GetProperty("brandOptions").EnumerateArray(), b => b.GetProperty("slug").GetString() == slug);
    }

    [Fact]
    public async Task Counts_below_five_people_are_never_shown()
    {
        var house = "Small " + Guid.NewGuid().ToString("N")[..8];
        var id = await Seed(house, 3, 3, null, 3, 0, 0);
        var summary = await Get($"/api/v1/fragrances/{id}/community");
        Assert.Equal(JsonValueKind.Null, summary.GetProperty("savers").ValueKind);
        Assert.Equal("none", summary.GetProperty("confidence").GetString());
        Assert.Equal(JsonValueKind.Null, summary.GetProperty("score").ValueKind);
    }

    [Fact]
    public async Task Saved_and_rising_lists_use_their_own_thresholds()
    {
        var house = "Mover " + Guid.NewGuid().ToString("N")[..8];
        var slug = house.ToLowerInvariant().Replace(' ', '-');
        var popular = await Seed(house, 0, 0, null, 25, 0, 0);
        var few = await Seed(house, 0, 0, null, 9, 0, 0);
        var rising = await Seed(house, 0, 0, null, 0, 12, 4); // 12 in the last 7 days vs 4 in the 28 before
        var flat = await Seed(house, 0, 0, null, 0, 3, 12); // slowing down

        var saved = await Get($"/api/v1/rankings?kind=saved&brand={slug}");
        Assert.Equal([popular], saved.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("fragranceId").GetString()));
        Assert.DoesNotContain(few, saved.ToString());

        var up = await Get($"/api/v1/rankings?kind=rising&brand={slug}");
        var ids = up.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("fragranceId").GetString()).ToList();
        Assert.Equal([rising], ids);
        Assert.DoesNotContain(flat, ids);
        Assert.Equal("up", up.GetProperty("items")[0].GetProperty("trend").GetString());
    }

    [Fact]
    public async Task An_empty_list_says_not_enough_data_instead_of_padding()
    {
        var page = await Get("/api/v1/rankings?kind=top&brand=no-such-house-" + Guid.NewGuid().ToString("N")[..8]);
        Assert.False(page.GetProperty("enoughData").GetBoolean());
        Assert.Empty(page.GetProperty("items").EnumerateArray());
    }

    [Theory]
    [InlineData("kind=nonsense")]
    [InlineData("kind=top&brand=%3Cscript%3E")]
    [InlineData("kind=top&family='%20or%201=1")]
    [InlineData("kind=top&brand=aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa")]
    [InlineData("")]
    public async Task Unknown_kinds_and_odd_filters_are_refused(string query)
    {
        var response = await TestUsers.NewClient(api).GetAsync("/api/v1/rankings?" + query);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Page_numbers_are_clamped_and_the_endpoint_is_cached_and_public()
    {
        var response = await TestUsers.NewClient(api).GetAsync("/api/v1/rankings?kind=top&page=-5");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("max-age=300", response.Headers.CacheControl?.ToString());
        var huge = await TestUsers.NewClient(api).GetAsync("/api/v1/rankings?kind=top&page=2147483647");
        Assert.Equal(HttpStatusCode.OK, huge.StatusCode);
    }
}
