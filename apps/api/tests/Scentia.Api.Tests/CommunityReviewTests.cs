using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Scentia.Api.Tests.Support;
using Scentia.Community.Domain;
using Scentia.Contracts;

namespace Scentia.Api.Tests;

public sealed class ReviewRulesTests
{
    [Theory]
    [InlineData("short", ReviewRules.TextProblem.TooShort)]
    [InlineData("Visit www.example.org for a better price on this scent", ReviewRules.TextProblem.Link)]
    [InlineData("Write me at someone@mail.test about this scent please", ReviewRules.TextProblem.Link)]
    [InlineData("Great <b>scent</b> that lasts all day long, loved it", ReviewRules.TextProblem.Markup)]
    [InlineData("Join our telegram group for cheap decants, good deal", ReviewRules.TextProblem.Blocked)]
    [InlineData("Warm, a little sweet and it lasts well on my skin.", ReviewRules.TextProblem.None)]
    public void Text_is_checked_and_never_silently_changed(string text, ReviewRules.TextProblem expected) =>
        Assert.Equal(expected, ReviewRules.CheckText(text, out _));

    [Fact]
    public void Too_long_text_is_refused() => Assert.Equal(ReviewRules.TextProblem.TooLong, ReviewRules.CheckText(new string('a', 1501), out _));

    [Fact]
    public void Chips_come_from_a_fixed_vocabulary()
    {
        Assert.Equal(["longevity:long", "season:winter", "season:autumn"], ReviewRules.CheckChips(["longevity:long", "season:winter", "season:autumn"])!);
        Assert.Null(ReviewRules.CheckChips(["longevity:forever"]));
        Assert.Null(ReviewRules.CheckChips(["colour:red"]));
        Assert.Null(ReviewRules.CheckChips(["longevity:long", "longevity:short"]));
        Assert.Empty(ReviewRules.CheckChips(null)!);
    }

    [Theory]
    [InlineData("ada_l", true)]
    [InlineData("Ada.Lovelace-1", true)]
    [InlineData("ab", false)]
    [InlineData("12345", false)]
    [InlineData("with space", false)]
    [InlineData("Admin", false)]
    [InlineData("a<script>", false)]
    [InlineData("averyveryveryverylongnickname", false)]
    [InlineData("\u0430dmin", false)] // Cyrillic a
    [InlineData("Adm1n", false)]
    [InlineData("AdrnIN", false)]
    [InlineData("a.d.m.i.n", false)]
    [InlineData("5cent1a", false)]
    [InlineData("M0derator", false)]
    [InlineData("\u03bf\u03bfps", false)] // Greek letters
    [InlineData("Gül_Şah", true)]
    [InlineData("çağlar.k", true)]
    [InlineData("Official", false)]
    [InlineData("Yönetici", false)]
    [InlineData("y0netici", false)]
    [InlineData("scentia_team", false)] // brand word inside
    [InlineData("Scentia-Fan", false)]
    [InlineData("Destek", false)]
    [InlineData("n1gger", false)]
    [InlineData("big_fuck", false)]
    [InlineData("Orospu", false)]
    [InlineData("S1ktir", false)]
    [InlineData("Cunt", false)] // whole word only
    [InlineData("Scunthorpe", true)]
    [InlineData("Dickens", true)]
    [InlineData("Dick.", false)]
    [InlineData("Nazım", true)]
    [InlineData("Nazi", false)]
    [InlineData("Shitake_Fan", true)]
    [InlineData("Badminton", true)]
    [InlineData("Mustafa", true)]
    [InlineData("Ayşe_Yılmaz", true)]
    public void Nicknames_follow_the_rules(string value, bool valid) => Assert.Equal(valid, NicknameRules.Valid(value, out _));

    [Fact]
    public void The_first_three_approved_reviews_are_held() =>
        Assert.Equal([ReviewStatus.Pending, ReviewStatus.Pending, ReviewStatus.Pending, ReviewStatus.Published],
            Enumerable.Range(0, 4).Select(ReviewRules.StatusFor).ToArray());
}

public sealed class ReviewFixture : ApiFixture
{
    protected override IReadOnlyDictionary<string, string?> ExtraConfiguration { get; } = new Dictionary<string, string?>
    {
        ["Community:MinAccountAgeHours"] = "0",
        ["Community:HeldReviews"] = "1",
        ["Community:MaxNewReviewsPerDay"] = "3",
        ["RateLimit:AdminPerMinute"] = "100000",
    };
}

public sealed class CommunityReviewApiTests(ReviewFixture api) : IClassFixture<ReviewFixture>
{
    private const string Good = "Warm and a little sweet, it lasts well on my skin.";

    private static Task<HttpResponseMessage> PutReview(HttpClient c, string id, string text = Good, string[]? chips = null) =>
        c.PutAsJsonAsync($"/api/v1/fragrances/{id}/review", new { text, chips });

    private async Task<(TestUser User, string Id)> Writer(string nickname, bool rate = true, string? id = null)
    {
        id ??= await TestUsers.SeedFragranceAsync(api, $"Scent {Guid.NewGuid():N}");
        var user = await TestUsers.SignedInAsync(api);
        Assert.Equal(HttpStatusCode.OK, (await user.Client.PutAsJsonAsync("/api/v1/me/nickname", new { nickname })).StatusCode);
        if (rate) await user.Client.PutAsJsonAsync($"/api/v1/fragrances/{id}/rating", new { stars = 4 });
        return (user, id);
    }

    private static string Nick() => "n" + Guid.NewGuid().ToString("N")[..10];

    private async Task<TestUser> Admin()
    {
        var admin = await TestUsers.SignedInAsync(api);
        await AdminHelpers.MakeAdminAsync(api, admin);
        return admin;
    }

    [Fact]
    public async Task Writing_needs_a_signed_in_user_and_reading_is_public()
    {
        var id = await TestUsers.SeedFragranceAsync(api, $"Scent {Guid.NewGuid():N}");
        var anonymous = TestUsers.NewClient(api);
        Assert.Equal(HttpStatusCode.Unauthorized, (await PutReview(anonymous, id)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.DeleteAsync($"/api/v1/fragrances/{id}/review")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.PutAsJsonAsync("/api/v1/me/nickname", new { nickname = "someone" })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.PostAsJsonAsync("/api/v1/reports", new { })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await anonymous.GetAsync($"/api/v1/fragrances/{id}/reviews")).StatusCode);
    }

    [Fact]
    public async Task Nicknames_are_unique_ignoring_case_and_change_at_most_once_a_month()
    {
        var a = await TestUsers.SignedInAsync(api);
        var b = await TestUsers.SignedInAsync(api);
        var name = Nick();
        Assert.Equal(HttpStatusCode.OK, (await a.Client.PutAsJsonAsync("/api/v1/me/nickname", new { nickname = name })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await b.Client.PutAsJsonAsync("/api/v1/me/nickname", new { nickname = name.ToUpperInvariant() })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await b.Client.PutAsJsonAsync("/api/v1/me/nickname", new { nickname = "Admin" })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await a.Client.PutAsJsonAsync("/api/v1/me/nickname", new { nickname = name.ToUpperInvariant() })).StatusCode); // capitalisation only
        Assert.Equal(HttpStatusCode.Conflict, (await a.Client.PutAsJsonAsync("/api/v1/me/nickname", new { nickname = Nick() })).StatusCode);
    }

    [Fact]
    public async Task A_review_needs_a_nickname_a_rating_and_good_text()
    {
        var id = await TestUsers.SeedFragranceAsync(api, $"Scent {Guid.NewGuid():N}");
        var user = await TestUsers.SignedInAsync(api);
        Assert.Equal(HttpStatusCode.Conflict, (await PutReview(user.Client, id)).StatusCode); // no nickname
        await user.Client.PutAsJsonAsync("/api/v1/me/nickname", new { nickname = Nick() });
        Assert.Equal(HttpStatusCode.Conflict, (await PutReview(user.Client, id)).StatusCode); // no rating
        await user.Client.PutAsJsonAsync($"/api/v1/fragrances/{id}/rating", new { stars = 5 });
        Assert.Equal(HttpStatusCode.BadRequest, (await PutReview(user.Client, id, "too short")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await PutReview(user.Client, id, "Buy it at www.cheap-scents.com right now, great deal")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await PutReview(user.Client, id, Good, ["longevity:forever"])).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await PutReview(user.Client, "no-such-scent")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await PutReview(user.Client, id, Good, ["longevity:long"])).StatusCode);
    }

    [Fact]
    public async Task The_first_review_is_held_until_a_moderator_approves_it_and_the_next_one_publishes_at_once()
    {
        var (user, id) = await Writer(Nick());
        var written = await AdminHelpers.Json(await PutReview(user.Client, id));
        Assert.Equal("pending", written.GetProperty("review").GetProperty("status").GetString());
        var reviewsUrl = $"/api/v1/fragrances/{id}/reviews";
        Assert.Equal(0, (await user.Client.GetFromJsonAsync<JsonElement>(reviewsUrl)).GetProperty("total").GetInt32());

        var admin = await Admin();
        var queue = await admin.Client.GetFromJsonAsync<JsonElement>("/api/v1/admin/moderation?view=pending");
        var row = queue.GetProperty("items").EnumerateArray().Single(r => r.GetProperty("fragranceId").GetString() == id);
        var reviewId = row.GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.NoContent, (await AdminHelpers.Post(admin, $"/api/v1/admin/moderation/{reviewId}/approve")).StatusCode);

        var list = await user.Client.GetFromJsonAsync<JsonElement>(reviewsUrl);
        Assert.Equal(1, list.GetProperty("total").GetInt32());
        var item = list.GetProperty("items")[0];
        Assert.Equal(4, item.GetProperty("stars").GetInt32());
        Assert.False(item.TryGetProperty("userId", out _));
        Assert.DoesNotContain(user.Id.ToString(), list.GetRawText(), StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(user.Email, list.GetRawText(), StringComparison.OrdinalIgnoreCase);

        // Second review of the same author: one approved review is enough in this fixture, so it publishes at once.
        var other = await TestUsers.SeedFragranceAsync(api, $"Scent {Guid.NewGuid():N}");
        await user.Client.PutAsJsonAsync($"/api/v1/fragrances/{other}/rating", new { stars = 3 });
        var second = await AdminHelpers.Json(await PutReview(user.Client, other));
        Assert.Equal("published", second.GetProperty("review").GetProperty("status").GetString());
    }

    [Fact]
    public async Task A_rejected_review_tells_the_author_the_reason_and_removing_needs_the_admin_password()
    {
        var (user, id) = await Writer(Nick());
        await PutReview(user.Client, id);
        var admin = await Admin();
        var queue = await admin.Client.GetFromJsonAsync<JsonElement>("/api/v1/admin/moderation?view=pending");
        var reviewId = queue.GetProperty("items").EnumerateArray().Single(r => r.GetProperty("fragranceId").GetString() == id).GetProperty("id").GetGuid();

        Assert.Equal(HttpStatusCode.Forbidden, (await AdminHelpers.Post(admin, $"/api/v1/admin/moderation/{reviewId}/reject", new { reason = "spam", password = "wrong password here" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await AdminHelpers.Post(admin, $"/api/v1/admin/moderation/{reviewId}/reject", new { reason = "made-up", password = admin.Password })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await AdminHelpers.Post(admin, $"/api/v1/admin/moderation/{reviewId}/reject", new { reason = "offtopic", password = admin.Password })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await AdminHelpers.Post(admin, $"/api/v1/admin/moderation/{reviewId}/approve")).StatusCode);

        var mine = await user.Client.GetFromJsonAsync<JsonElement>($"/api/v1/me/fragrances/{id}/review");
        Assert.Equal("rejected", mine.GetProperty("review").GetProperty("status").GetString());
        Assert.Equal("offtopic", mine.GetProperty("review").GetProperty("reason").GetString());

        var audit = await admin.Client.GetFromJsonAsync<JsonElement>("/api/v1/admin/audit");
        Assert.Contains(audit.GetProperty("items").EnumerateArray(), a => a.GetProperty("action").GetString() == "community.moderate" && a.GetProperty("targetId").GetString() == reviewId.ToString());
    }

    [Fact]
    public async Task Reports_need_a_published_review_and_a_fixed_reason_and_hiding_removes_it_from_the_page()
    {
        var (author, id) = await Writer(Nick());
        var admin = await Admin();
        await PutReview(author.Client, id);
        var reviewId = (await admin.Client.GetFromJsonAsync<JsonElement>("/api/v1/admin/moderation?view=pending"))
            .GetProperty("items").EnumerateArray().Single(r => r.GetProperty("fragranceId").GetString() == id).GetProperty("id").GetGuid();
        var reader = await TestUsers.SignedInAsync(api);

        // Held reviews cannot be reported (they are not public).
        Assert.Equal(HttpStatusCode.NotFound, (await reader.Client.PostAsJsonAsync("/api/v1/reports", new { targetType = "review", targetId = reviewId, reason = "spam" })).StatusCode);
        await AdminHelpers.Post(admin, $"/api/v1/admin/moderation/{reviewId}/approve");

        Assert.Equal(HttpStatusCode.BadRequest, (await reader.Client.PostAsJsonAsync("/api/v1/reports", new { targetType = "review", targetId = reviewId, reason = "dislike" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await reader.Client.PostAsJsonAsync("/api/v1/reports", new { targetType = "user", targetId = reviewId, reason = "spam" })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await author.Client.PostAsJsonAsync("/api/v1/reports", new { targetType = "review", targetId = reviewId, reason = "spam" })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await reader.Client.PostAsJsonAsync("/api/v1/reports", new { targetType = "review", targetId = reviewId, reason = "abuse", note = "rude" })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await reader.Client.PostAsJsonAsync("/api/v1/reports", new { targetType = "review", targetId = reviewId, reason = "abuse" })).StatusCode);

        var reported = await admin.Client.GetFromJsonAsync<JsonElement>("/api/v1/admin/moderation?view=reported");
        Assert.Equal(1, reported.GetProperty("items").EnumerateArray().Single(r => r.GetProperty("id").GetGuid() == reviewId).GetProperty("reportCount").GetInt32());

        Assert.Equal(HttpStatusCode.NoContent, (await AdminHelpers.Post(admin, $"/api/v1/admin/moderation/{reviewId}/hide", new { reason = "abuse", password = admin.Password })).StatusCode);
        Assert.Equal(0, (await reader.Client.GetFromJsonAsync<JsonElement>($"/api/v1/fragrances/{id}/reviews")).GetProperty("total").GetInt32());
        Assert.Equal(HttpStatusCode.Conflict, (await PutReview(author.Client, id, Good + " Edited.")).StatusCode); // hidden: no edit, only delete
        Assert.Equal(HttpStatusCode.NoContent, (await AdminHelpers.Post(admin, $"/api/v1/admin/moderation/{reviewId}/restore")).StatusCode);
        Assert.Equal(1, (await reader.Client.GetFromJsonAsync<JsonElement>($"/api/v1/fragrances/{id}/reviews")).GetProperty("total").GetInt32());
    }

    [Fact]
    public async Task The_daily_cap_on_new_reviews_holds()
    {
        var user = await TestUsers.SignedInAsync(api);
        await user.Client.PutAsJsonAsync("/api/v1/me/nickname", new { nickname = Nick() });
        var codes = new List<HttpStatusCode>();
        for (var i = 0; i < 4; i++)
        {
            var id = await TestUsers.SeedFragranceAsync(api, $"Scent {Guid.NewGuid():N}");
            await user.Client.PutAsJsonAsync($"/api/v1/fragrances/{id}/rating", new { stars = 3 });
            codes.Add((await PutReview(user.Client, id)).StatusCode);
        }

        Assert.Equal([HttpStatusCode.OK, HttpStatusCode.OK, HttpStatusCode.OK, HttpStatusCode.TooManyRequests], codes);
    }

    [Fact]
    public async Task Only_the_author_can_change_or_delete_a_review_and_erase_removes_everything()
    {
        var (author, id) = await Writer(Nick());
        await PutReview(author.Client, id);
        var stranger = await TestUsers.SignedInAsync(api);
        await stranger.Client.DeleteAsync($"/api/v1/fragrances/{id}/review"); // only ever touches the caller's own review
        Assert.NotNull((await author.Client.GetFromJsonAsync<JsonElement>($"/api/v1/me/fragrances/{id}/review")).GetProperty("review").GetRawText());
        Assert.Equal(JsonValueKind.Object, (await author.Client.GetFromJsonAsync<JsonElement>($"/api/v1/me/fragrances/{id}/review")).GetProperty("review").ValueKind);

        await using var scope = api.Factory.Services.CreateAsyncScope();
        var exporter = scope.ServiceProvider.GetServices<IUserDataExporter>().Single(e => e.Name == "community");
        var json = JsonSerializer.Serialize(await exporter.ExportAsync(author.Id, CancellationToken.None));
        Assert.Contains("warm and a little sweet", json, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("nickname", json);

        await scope.ServiceProvider.GetServices<IUserDataEraser>().Single(e => e.Name == "community").EraseAsync(author.Id, CancellationToken.None);
        Assert.Equal(JsonValueKind.Null, (await author.Client.GetFromJsonAsync<JsonElement>($"/api/v1/me/fragrances/{id}/review")).GetProperty("review").ValueKind);
        Assert.Equal(JsonValueKind.Null, (await author.Client.GetFromJsonAsync<JsonElement>("/api/v1/me/nickname")).GetProperty("nickname").ValueKind);
    }
}
