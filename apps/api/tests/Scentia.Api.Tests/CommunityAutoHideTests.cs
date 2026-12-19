using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Scentia.Api.Tests.Support;

namespace Scentia.Api.Tests;

/// <summary>Reporters of any account age count here, so the threshold itself can be tested.</summary>
public sealed class AutoHideFixture : ApiFixture
{
    protected override IReadOnlyDictionary<string, string?> ExtraConfiguration { get; } = new Dictionary<string, string?>
    {
        ["Community:MinAccountAgeHours"] = "0",
        ["Community:HeldReviews"] = "0",
        ["Community:AutoHideReports"] = "3",
        ["Community:ReporterMinAgeDays"] = "0",
        ["RateLimit:AdminPerMinute"] = "100000",
    };
}

/// <summary>With the default 7 days, brand-new accounts cannot hide anything however many they are.</summary>
public sealed class YoungReportersFixture : ApiFixture
{
    protected override IReadOnlyDictionary<string, string?> ExtraConfiguration { get; } = new Dictionary<string, string?>
    {
        ["Community:MinAccountAgeHours"] = "0",
        ["Community:HeldReviews"] = "0",
        ["Community:AutoHideReports"] = "3",
    };
}

public static class AutoHideHelpers
{
    public const string Text = "Warm and a little sweet, it lasts well on my skin.";

    public static async Task<(Guid ReviewId, string FragranceId, TestUser Author)> PublishedReview(ApiFixture api)
    {
        var id = await TestUsers.SeedFragranceAsync(api, $"Scent {Guid.NewGuid():N}");
        var author = await TestUsers.SignedInAsync(api);
        await author.Client.PutAsJsonAsync("/api/v1/me/nickname", new { nickname = "n" + Guid.NewGuid().ToString("N")[..10] });
        await author.Client.PutAsJsonAsync($"/api/v1/fragrances/{id}/rating", new { stars = 4 });
        Assert.Equal(HttpStatusCode.OK, (await author.Client.PutAsJsonAsync($"/api/v1/fragrances/{id}/review", new { text = Text })).StatusCode);
        var reviews = await author.Client.GetFromJsonAsync<JsonElement>($"/api/v1/fragrances/{id}/reviews");
        return (reviews.GetProperty("items").EnumerateArray().Single().GetProperty("id").GetGuid(), id, author);
    }

    public static async Task<HttpStatusCode> Report(ApiFixture api, Guid reviewId)
    {
        var reporter = await TestUsers.SignedInAsync(api);
        return (await reporter.Client.PostAsJsonAsync("/api/v1/reports", new { targetType = "review", targetId = reviewId, reason = "abuse" })).StatusCode;
    }

    public static async Task<int> Visible(ApiFixture api, string fragranceId) =>
        (await TestUsers.NewClient(api).GetFromJsonAsync<JsonElement>($"/api/v1/fragrances/{fragranceId}/reviews")).GetProperty("total").GetInt32();
}

public sealed class CommunityAutoHideTests(AutoHideFixture api) : IClassFixture<AutoHideFixture>
{
    [Fact]
    public async Task Three_different_reporters_hide_a_review_and_a_moderator_can_restore_it()
    {
        var (reviewId, fragranceId, _) = await AutoHideHelpers.PublishedReview(api);
        await AutoHideHelpers.Report(api, reviewId);
        await AutoHideHelpers.Report(api, reviewId);
        Assert.Equal(1, await AutoHideHelpers.Visible(api, fragranceId));
        Assert.Equal(HttpStatusCode.NoContent, await AutoHideHelpers.Report(api, reviewId));
        Assert.Equal(0, await AutoHideHelpers.Visible(api, fragranceId));

        var admin = await AdminHelpers.MakeAdminAsync(api, await TestUsers.SignedInAsync(api));
        var hidden = await admin.Client.GetFromJsonAsync<JsonElement>("/api/v1/admin/moderation?view=hidden");
        var row = hidden.GetProperty("items").EnumerateArray().Single(r => r.GetProperty("id").GetGuid() == reviewId);
        Assert.Equal("hidden", row.GetProperty("status").GetString());
        Assert.Equal(HttpStatusCode.NoContent, (await AdminHelpers.Post(admin, $"/api/v1/admin/moderation/{reviewId}/restore")).StatusCode);
        Assert.Equal(1, await AutoHideHelpers.Visible(api, fragranceId));
    }

    [Fact]
    public async Task The_same_person_reporting_twice_counts_once()
    {
        var (reviewId, fragranceId, _) = await AutoHideHelpers.PublishedReview(api);
        var reporter = await TestUsers.SignedInAsync(api);
        for (var i = 0; i < 4; i++)
        {
            await reporter.Client.PostAsJsonAsync("/api/v1/reports", new { targetType = "review", targetId = reviewId, reason = "spam" });
        }

        Assert.Equal(1, await AutoHideHelpers.Visible(api, fragranceId));
    }
}

public sealed class CommunityYoungReportersTests(YoungReportersFixture api) : IClassFixture<YoungReportersFixture>
{
    [Fact]
    public async Task Brand_new_accounts_cannot_hide_a_review_together()
    {
        var (reviewId, fragranceId, _) = await AutoHideHelpers.PublishedReview(api);
        for (var i = 0; i < 5; i++)
        {
            Assert.Equal(HttpStatusCode.NoContent, await AutoHideHelpers.Report(api, reviewId));
        }

        Assert.Equal(1, await AutoHideHelpers.Visible(api, fragranceId));
    }
}
