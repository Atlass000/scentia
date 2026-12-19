using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Scentia.Api.Tests.Support;
using Scentia.Community.Application;
using Scentia.Community.Domain;
using Scentia.Contracts;

namespace Scentia.Api.Tests;

public sealed class CommunityRulesTests
{
    [Theory]
    [InlineData(1, true)]
    [InlineData(5, true)]
    [InlineData(0, false)]
    [InlineData(6, false)]
    [InlineData(-1, false)]
    public void Only_one_to_five_stars_are_valid(int stars, bool valid) => Assert.Equal(valid, CommunityRules.ValidStars(stars));

    [Fact]
    public void The_average_stays_hidden_until_enough_people_rated()
    {
        Assert.Null(CommunityRules.Average(new RatingTotals(4, 20), 5));
        Assert.Null(CommunityRules.Average(new RatingTotals(0, 0), 5));
        Assert.Equal(4.2, CommunityRules.Average(new RatingTotals(5, 21), 5));
        Assert.Equal(3.7, CommunityRules.Average(new RatingTotals(3, 11), 3));
    }
}

/// <summary>Zero account-age wait and a small threshold, so one test can reach the average.</summary>
public sealed class CommunityFixture : ApiFixture
{
    protected override IReadOnlyDictionary<string, string?> ExtraConfiguration { get; } = new Dictionary<string, string?>
    {
        ["Community:MinAccountAgeHours"] = "0",
        ["Community:MinRatingsForAverage"] = "3",
    };
}

public sealed class CommunityRatingTests(CommunityFixture api) : IClassFixture<CommunityFixture>
{
    private static Task<HttpResponseMessage> Put(HttpClient c, string id, int stars) =>
        c.PutAsJsonAsync($"/api/v1/fragrances/{id}/rating", new { stars });

    private static async Task<JsonElement> Summary(HttpClient c, string id) =>
        (await c.GetFromJsonAsync<JsonElement>($"/api/v1/fragrances/{id}/community")).Clone();

    [Fact]
    public async Task Writing_needs_a_signed_in_user_but_the_summary_is_public()
    {
        var id = await TestUsers.SeedFragranceAsync(api, $"Scent {Guid.NewGuid():N}");
        var anonymous = TestUsers.NewClient(api);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Put(anonymous, id, 5)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.DeleteAsync($"/api/v1/fragrances/{id}/rating")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync($"/api/v1/me/fragrances/{id}/rating")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await anonymous.GetAsync($"/api/v1/fragrances/{id}/community")).StatusCode);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(6)]
    [InlineData(-3)]
    public async Task Stars_outside_one_to_five_are_refused(int stars)
    {
        var id = await TestUsers.SeedFragranceAsync(api, $"Scent {Guid.NewGuid():N}");
        var user = await TestUsers.SignedInAsync(api);
        Assert.Equal(HttpStatusCode.BadRequest, (await Put(user.Client, id, stars)).StatusCode);
    }

    [Fact]
    public async Task An_unknown_fragrance_or_a_malformed_id_cannot_be_rated()
    {
        var user = await TestUsers.SignedInAsync(api);
        Assert.Equal(HttpStatusCode.NotFound, (await Put(user.Client, "no-such-scent", 4)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await user.Client.GetAsync("/api/v1/fragrances/no-such-scent/community")).StatusCode);
        Assert.NotEqual(HttpStatusCode.OK, (await Put(user.Client, "UPPER'--;", 4)).StatusCode);
    }

    [Fact]
    public async Task A_rating_can_be_set_changed_and_removed_and_each_user_has_one()
    {
        var id = await TestUsers.SeedFragranceAsync(api, $"Scent {Guid.NewGuid():N}");
        var user = await TestUsers.SignedInAsync(api);

        Assert.Equal(HttpStatusCode.OK, (await Put(user.Client, id, 4)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Put(user.Client, id, 2)).StatusCode);
        var mine = await user.Client.GetFromJsonAsync<JsonElement>($"/api/v1/me/fragrances/{id}/rating");
        Assert.Equal(2, mine.GetProperty("stars").GetInt32());
        Assert.Equal(1, (await Summary(user.Client, id)).GetProperty("ratingCount").GetInt32());

        Assert.Equal(HttpStatusCode.NoContent, (await user.Client.DeleteAsync($"/api/v1/fragrances/{id}/rating")).StatusCode);
        Assert.Equal(0, (await Summary(user.Client, id)).GetProperty("ratingCount").GetInt32());
    }

    [Fact]
    public async Task The_average_appears_only_after_the_threshold_and_exposes_no_user_data()
    {
        var id = await TestUsers.SeedFragranceAsync(api, $"Scent {Guid.NewGuid():N}");
        var users = new List<TestUser>();
        for (var i = 0; i < 3; i++) users.Add(await TestUsers.SignedInAsync(api));

        await Put(users[0].Client, id, 5);
        await Put(users[1].Client, id, 4);
        var early = await Summary(users[0].Client, id);
        Assert.False(early.GetProperty("enoughRatings").GetBoolean());
        Assert.Equal(JsonValueKind.Null, early.GetProperty("average").ValueKind);

        await Put(users[2].Client, id, 3);
        var raw = await users[0].Client.GetStringAsync($"/api/v1/fragrances/{id}/community");
        var summary = JsonDocument.Parse(raw).RootElement;
        Assert.True(summary.GetProperty("enoughRatings").GetBoolean());
        Assert.Equal(4.0, summary.GetProperty("average").GetDouble());
        Assert.Equal(3, summary.GetProperty("ratingCount").GetInt32());
        Assert.All(users, u => Assert.DoesNotContain(u.Id.ToString(), raw, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task Export_lists_the_users_ratings_and_erase_removes_them()
    {
        var id = await TestUsers.SeedFragranceAsync(api, $"Scent {Guid.NewGuid():N}");
        var user = await TestUsers.SignedInAsync(api);
        await Put(user.Client, id, 5);

        await using var scope = api.Factory.Services.CreateAsyncScope();
        var exporters = scope.ServiceProvider.GetServices<IUserDataExporter>().Where(e => e.Name == "community").ToList();
        var erasers = scope.ServiceProvider.GetServices<IUserDataEraser>().Where(e => e.Name == "community").ToList();
        Assert.Single(exporters);
        Assert.Single(erasers);

        var json = JsonSerializer.Serialize(await exporters[0].ExportAsync(user.Id, CancellationToken.None));
        Assert.Contains(id, json);

        await erasers[0].EraseAsync(user.Id, CancellationToken.None);
        Assert.Equal(0, (await Summary(user.Client, id)).GetProperty("ratingCount").GetInt32());
    }
}

/// <summary>Default settings: a brand-new account has to wait before it can rate.</summary>
public sealed class CommunityNewAccountTests(ApiFixture api) : IClassFixture<ApiFixture>
{
    [Fact]
    public async Task A_brand_new_account_cannot_rate_yet()
    {
        var id = await TestUsers.SeedFragranceAsync(api, $"Scent {Guid.NewGuid():N}");
        var user = await TestUsers.SignedInAsync(api);
        var response = await user.Client.PutAsJsonAsync($"/api/v1/fragrances/{id}/rating", new { stars = 5 });
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }
}
