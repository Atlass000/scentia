using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Scentia.Api.Tests.Support;

namespace Scentia.Api.Tests;

/// <summary>Red team for the community module (F5): our own code only. Report in docs/security-gates/F5-community.md.</summary>
public sealed class CommunityRedTeamTests(ReviewFixture api) : IClassFixture<ReviewFixture>
{
    private const string Good = "Warm and a little sweet, it lasts well on my skin.";

    private async Task<(TestUser User, string Id)> Writer()
    {
        var id = await TestUsers.SeedFragranceAsync(api, $"Scent {Guid.NewGuid():N}");
        var user = await TestUsers.SignedInAsync(api);
        await user.Client.PutAsJsonAsync("/api/v1/me/nickname", new { nickname = "r" + Guid.NewGuid().ToString("N")[..10] });
        await user.Client.PutAsJsonAsync($"/api/v1/fragrances/{id}/rating", new { stars = 4 });
        return (user, id);
    }

    // RT-F5-a: hostile text is kept as plain text, never executed or used in SQL.
    [Theory]
    [InlineData("It smells like '; DROP TABLE community.reviews; -- and nothing else at all")]
    [InlineData("Unicode and emoji are fine 🌹 and so are quotes \"double\" and 'single' ones")]
    public async Task RT_F5_a_sql_looking_text_is_stored_as_text(string text)
    {
        var (user, id) = await Writer();
        Assert.Equal(HttpStatusCode.OK, (await user.Client.PutAsJsonAsync($"/api/v1/fragrances/{id}/review", new { text })).StatusCode);
        var mine = await user.Client.GetFromJsonAsync<JsonElement>($"/api/v1/me/fragrances/{id}/review");
        Assert.Equal(text, mine.GetProperty("review").GetProperty("text").GetString());
    }

    // RT-F5-b: markup and script cannot be stored at all.
    [Theory]
    [InlineData("<script>alert(1)</script> and some more words to be long enough")]
    [InlineData("A review with an <img src=x onerror=alert(1)> tag inside of it")]
    [InlineData("Click [here](javascript:alert(1)) for more about this scent today")]
    public async Task RT_F5_b_markup_and_script_links_are_refused(string text)
    {
        var (user, id) = await Writer();
        Assert.Equal(HttpStatusCode.BadRequest, (await user.Client.PutAsJsonAsync($"/api/v1/fragrances/{id}/review", new { text })).StatusCode);
    }

    // RT-F5-c: a forged user id or status in the body changes nothing; the session decides who writes and moderators decide the status.
    [Fact]
    public async Task RT_F5_c_forged_user_and_status_fields_are_ignored()
    {
        var (victim, id) = await Writer();
        await victim.Client.PutAsJsonAsync($"/api/v1/fragrances/{id}/review", new { text = Good });
        var (attacker, _) = await Writer();
        await attacker.Client.PutAsJsonAsync($"/api/v1/fragrances/{id}/rating", new { stars = 1, userId = victim.Id });
        await attacker.Client.PutAsJsonAsync($"/api/v1/fragrances/{id}/review", new { text = Good + " (attacker)", userId = victim.Id, status = "published" });

        var victimReview = await victim.Client.GetFromJsonAsync<JsonElement>($"/api/v1/me/fragrances/{id}/review");
        Assert.Equal(Good, victimReview.GetProperty("review").GetProperty("text").GetString());
        var victimRating = await victim.Client.GetFromJsonAsync<JsonElement>($"/api/v1/me/fragrances/{id}/rating");
        Assert.Equal(4, victimRating.GetProperty("stars").GetInt32());
        var attackerReview = await attacker.Client.GetFromJsonAsync<JsonElement>($"/api/v1/me/fragrances/{id}/review");
        Assert.Equal("pending", attackerReview.GetProperty("review").GetProperty("status").GetString()); // not "published"
    }

    // RT-F5-d: a page on another site cannot write for a signed-in user.
    [Theory]
    [InlineData("https://evil.example")]
    [InlineData("null")]
    public async Task RT_F5_d_writes_from_another_origin_are_refused(string origin)
    {
        var (user, id) = await Writer();
        var request = new HttpRequestMessage(HttpMethod.Put, $"/api/v1/fragrances/{id}/review") { Content = JsonContent.Create(new { text = Good }) };
        request.Headers.Remove("Origin");
        request.Headers.Add("Origin", origin);
        Assert.Equal(HttpStatusCode.Forbidden, (await user.Client.SendAsync(request)).StatusCode);
        Assert.Equal(JsonValueKind.Null, (await user.Client.GetFromJsonAsync<JsonElement>($"/api/v1/me/fragrances/{id}/review")).GetProperty("review").ValueKind);
    }

    // RT-F5-e: public answers carry no cookie, no user id, no e-mail and no moderation reason.
    [Fact]
    public async Task RT_F5_e_public_answers_leak_nothing_about_people()
    {
        var (user, id) = await Writer();
        await user.Client.PutAsJsonAsync($"/api/v1/fragrances/{id}/review", new { text = Good });
        var admin = await TestUsers.SignedInAsync(api);
        await AdminHelpers.MakeAdminAsync(api, admin);
        var queue = await admin.Client.GetFromJsonAsync<JsonElement>("/api/v1/admin/moderation?view=pending");
        var reviewId = queue.GetProperty("items").EnumerateArray().Single(r => r.GetProperty("fragranceId").GetString() == id).GetProperty("id").GetGuid();
        await AdminHelpers.Post(admin, $"/api/v1/admin/moderation/{reviewId}/approve");

        var anonymous = TestUsers.NewClient(api);
        foreach (var url in new[] { $"/api/v1/fragrances/{id}/reviews", $"/api/v1/fragrances/{id}/community" })
        {
            var response = await anonymous.GetAsync(url);
            var body = await response.Content.ReadAsStringAsync();
            Assert.False(response.Headers.Contains("Set-Cookie"));
            Assert.DoesNotContain(user.Id.ToString(), body, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(user.Email, body, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("reason", body, StringComparison.OrdinalIgnoreCase);
        }
    }

    // RT-F5-f: nobody but the admin policy reaches the moderation queue, and ordinary users cannot decide on reviews.
    [Fact]
    public async Task RT_F5_f_ordinary_users_cannot_moderate()
    {
        var (user, id) = await Writer();
        await user.Client.PutAsJsonAsync($"/api/v1/fragrances/{id}/review", new { text = Good });
        Assert.Equal(HttpStatusCode.Forbidden, (await user.Client.GetAsync("/api/v1/admin/moderation?view=pending")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await AdminHelpers.Post(user, $"/api/v1/admin/moderation/{Guid.NewGuid()}/approve")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await TestUsers.NewClient(api).GetAsync("/api/v1/admin/moderation?view=pending")).StatusCode);
    }

    // RT-F5-g: a user cannot see or change another user's private collection, and probing ids gives the same 404 for private, hidden and unknown.
    [Fact]
    public async Task RT_F5_g_private_collections_are_invisible_to_others()
    {
        var owner = await TestUsers.SignedInAsync(api);
        var created = await AdminHelpers.Json(await owner.Client.PostAsJsonAsync("/api/v1/me/collections", new { name = "Secret list" }));
        var id = created.GetProperty("id").GetGuid();
        var other = await TestUsers.SignedInAsync(api);
        var anonymous = TestUsers.NewClient(api);

        foreach (var client in new[] { other.Client, anonymous })
        {
            var asPublic = await client.GetAsync($"/api/v1/collections/{id}");
            var unknown = await client.GetAsync($"/api/v1/collections/{Guid.NewGuid()}");
            Assert.Equal(HttpStatusCode.NotFound, asPublic.StatusCode);
            static string WithoutTrace(string body) => System.Text.RegularExpressions.Regex.Replace(body, "\"traceId\":\"[^\"]*\"", "");
            Assert.Equal(WithoutTrace(await unknown.Content.ReadAsStringAsync()), WithoutTrace(await asPublic.Content.ReadAsStringAsync()));
        }

        Assert.Equal(HttpStatusCode.NotFound, (await other.Client.GetAsync($"/api/v1/me/collections/{id}")).StatusCode);
        Assert.DoesNotContain("Secret list", await other.Client.GetStringAsync("/api/v1/me/collections"));
    }

    // RT-F5-h: someone who files report after report cannot flood a review: one report per user and item.
    [Fact]
    public async Task RT_F5_h_one_report_per_user_and_item()
    {
        var (author, id) = await Writer();
        await author.Client.PutAsJsonAsync($"/api/v1/fragrances/{id}/review", new { text = Good });
        var admin = await TestUsers.SignedInAsync(api);
        await AdminHelpers.MakeAdminAsync(api, admin);
        var queue = await admin.Client.GetFromJsonAsync<JsonElement>("/api/v1/admin/moderation?view=pending");
        var reviewId = queue.GetProperty("items").EnumerateArray().Single(r => r.GetProperty("fragranceId").GetString() == id).GetProperty("id").GetGuid();
        await AdminHelpers.Post(admin, $"/api/v1/admin/moderation/{reviewId}/approve");

        var reporter = await TestUsers.SignedInAsync(api);
        var codes = new List<HttpStatusCode>();
        for (var i = 0; i < 3; i++) codes.Add((await reporter.Client.PostAsJsonAsync("/api/v1/reports", new { targetType = "review", targetId = reviewId, reason = "spam" })).StatusCode);
        Assert.Equal([HttpStatusCode.NoContent, HttpStatusCode.Conflict, HttpStatusCode.Conflict], codes);
        var reported = await admin.Client.GetFromJsonAsync<JsonElement>("/api/v1/admin/moderation?view=reported");
        Assert.Equal(1, reported.GetProperty("items").EnumerateArray().Single(r => r.GetProperty("id").GetGuid() == reviewId).GetProperty("reportCount").GetInt32());
    }
}
