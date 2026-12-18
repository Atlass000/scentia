using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Scentia.Api.Tests.Support;
using Scentia.Contracts;

namespace Scentia.Api.Tests;

/// <summary>Makes chosen users "essential" without going through payments.</summary>
public sealed class FakePaidPlans : IPaidPlanSource
{
    public ConcurrentDictionary<Guid, string> Plans { get; } = new();

    public Task<PlanLimits?> GetAsync(Guid userId, CancellationToken cancellationToken) =>
        Task.FromResult<PlanLimits?>(Plans.TryGetValue(userId, out var code) ? new PlanLimits(code, 10, 100, int.MaxValue) : null);
}

public sealed class TasteFixture : ApiFixture
{
    public FakePaidPlans Paid { get; } = new();

    protected override void ConfigureTestServices(IServiceCollection services) => services.AddSingleton<IPaidPlanSource>(Paid);
}

public sealed class TasteProfileTests(TasteFixture api) : IClassFixture<TasteFixture>
{
    private static async Task<JsonElement> Json(HttpResponseMessage r) => (await r.Content.ReadFromJsonAsync<JsonElement>()).Clone();

    private async Task<TestUser> PaidUserAsync()
    {
        var user = await TestUsers.SignedInAsync(api);
        api.Paid.Plans[user.Id] = "essential";
        return user;
    }

    private static readonly object Good = new
    {
        likedNotes = new[] { "oud", "vanilla" }, avoidedNotes = new[] { "rose" }, likedFamilies = new[] { "woody" },
        strength = "strong", seasons = new[] { "autumn" }, quizAnswers = new[] { "a", "b", "c", "d", "e" },
    };

    [Fact]
    public async Task Taste_endpoints_need_a_signed_in_user()
    {
        var anonymous = api.Factory.CreateClient();
        foreach (var method in new[] { HttpMethod.Get, HttpMethod.Put, HttpMethod.Delete })
        {
            var response = await anonymous.SendAsync(new HttpRequestMessage(method, "/api/v1/me/taste") { Headers = { { "Origin", "https://app.test" } } });
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        }
    }

    [Fact]
    public async Task A_free_user_can_read_the_state_but_cannot_save()
    {
        var user = await TestUsers.SignedInAsync(api);

        var state = await Json(await user.Client.GetAsync("/api/v1/me/taste"));
        Assert.False(state.GetProperty("canSave").GetBoolean());
        var put = await user.Client.PutAsJsonAsync("/api/v1/me/taste", Good);
        Assert.Equal(HttpStatusCode.Forbidden, put.StatusCode);
        Assert.Equal("plan_required", (await Json(put)).GetProperty("code").GetString());
    }

    [Fact]
    public async Task A_paid_user_saves_reads_and_deletes_a_profile_and_it_is_in_the_export()
    {
        var user = await PaidUserAsync();

        Assert.Equal(HttpStatusCode.NoContent, (await user.Client.PutAsJsonAsync("/api/v1/me/taste", Good)).StatusCode);
        var state = await Json(await user.Client.GetAsync("/api/v1/me/taste"));
        Assert.True(state.GetProperty("canSave").GetBoolean());
        Assert.Equal("strong", state.GetProperty("profile").GetProperty("strength").GetString());
        Assert.Equal(5, state.GetProperty("profile").GetProperty("quizAnswers").GetArrayLength());

        var export = await user.Client.GetStringAsync("/api/v1/me/export");
        Assert.Contains("tasteProfile", export);

        Assert.Equal(HttpStatusCode.NoContent, (await user.Client.DeleteAsync("/api/v1/me/taste")).StatusCode);
        Assert.Equal(JsonValueKind.Null, (await Json(await user.Client.GetAsync("/api/v1/me/taste"))).GetProperty("profile").ValueKind);
    }

    [Theory]
    [InlineData("unknown note", "{\"likedNotes\":[\"no-such-note\"]}")]
    [InlineData("liked and avoided", "{\"likedNotes\":[\"oud\"],\"avoidedNotes\":[\"oud\"]}")]
    [InlineData("bad strength", "{\"strength\":\"extreme\"}")]
    [InlineData("bad season", "{\"seasons\":[\"monsoon\"]}")]
    [InlineData("unknown family", "{\"likedFamilies\":[\"nonsense\"]}")]
    [InlineData("quiz with three answers", "{\"quizAnswers\":[\"a\",\"b\",\"c\"]}")]
    [InlineData("quiz with markup", "{\"quizAnswers\":[\"<b>\",\"b\",\"c\",\"d\",\"e\"]}")]
    public async Task Invalid_profiles_are_rejected_and_not_stored(string _, string body)
    {
        var user = await PaidUserAsync();

        var response = await user.Client.PutAsync("/api/v1/me/taste", new StringContent(body, System.Text.Encoding.UTF8, "application/json"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(JsonValueKind.Null, (await Json(await user.Client.GetAsync("/api/v1/me/taste"))).GetProperty("profile").ValueKind);
    }

    [Fact]
    public async Task Too_many_notes_are_rejected()
    {
        var user = await PaidUserAsync();
        var many = Enumerable.Range(0, 21).Select(i => $"n{i}").ToArray();

        Assert.Equal(HttpStatusCode.BadRequest, (await user.Client.PutAsJsonAsync("/api/v1/me/taste", new { likedNotes = many })).StatusCode);
    }

    [Fact]
    public async Task Users_never_see_each_others_profiles()
    {
        var a = await PaidUserAsync();
        var b = await PaidUserAsync();
        await a.Client.PutAsJsonAsync("/api/v1/me/taste", Good);

        var other = await Json(await b.Client.GetAsync("/api/v1/me/taste"));

        Assert.Equal(JsonValueKind.Null, other.GetProperty("profile").ValueKind);
    }

    [Fact]
    public async Task Downgrading_keeps_the_stored_profile_readable_but_blocks_new_saves()
    {
        var user = await PaidUserAsync();
        await user.Client.PutAsJsonAsync("/api/v1/me/taste", Good);
        api.Paid.Plans.TryRemove(user.Id, out _);

        var state = await Json(await user.Client.GetAsync("/api/v1/me/taste"));

        Assert.False(state.GetProperty("canSave").GetBoolean());
        Assert.Equal("strong", state.GetProperty("profile").GetProperty("strength").GetString());
        Assert.Equal(HttpStatusCode.Forbidden, (await user.Client.PutAsJsonAsync("/api/v1/me/taste", Good)).StatusCode);
    }

    [Fact]
    public async Task The_quiz_suggests_a_profile_for_any_signed_in_user_and_stores_nothing()
    {
        var user = await TestUsers.SignedInAsync(api);

        var response = await user.Client.PostAsJsonAsync("/api/v1/me/taste/quiz", new { answers = new[] { "evening", "winter", "woody+sweet", "floral", "strong" } });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var suggestion = await Json(response);
        Assert.Equal("strong", suggestion.GetProperty("strength").GetString());
        Assert.Contains("woody", suggestion.GetProperty("likedFamilies").EnumerateArray().Select(x => x.GetString()));
        Assert.Contains("rose", suggestion.GetProperty("avoidedNotes").EnumerateArray().Select(x => x.GetString()));
        Assert.Equal(JsonValueKind.Null, (await Json(await user.Client.GetAsync("/api/v1/me/taste"))).GetProperty("profile").ValueKind);
    }

    [Fact]
    public async Task A_dislike_wins_over_a_like_in_the_quiz()
    {
        var user = await TestUsers.SignedInAsync(api);

        var s = await Json(await user.Client.PostAsJsonAsync("/api/v1/me/taste/quiz", new { answers = new[] { "daily", "any", "floral+woody", "floral", "light" } }));

        Assert.DoesNotContain("floral", s.GetProperty("likedFamilies").EnumerateArray().Select(x => x.GetString()));
        Assert.DoesNotContain("rose", s.GetProperty("likedNotes").EnumerateArray().Select(x => x.GetString()));
        Assert.Equal(0, s.GetProperty("seasons").GetArrayLength());
    }

    [Theory]
    [InlineData("{\"answers\":[\"daily\",\"any\",\"woody\",\"none\"]}")]
    [InlineData("{\"answers\":[\"nope\",\"any\",\"woody\",\"none\",\"light\"]}")]
    [InlineData("{\"answers\":[\"daily\",\"any\",\"woody+floral+fresh+sweet\",\"none\",\"light\"]}")]
    [InlineData("{\"answers\":[\"daily\",\"any\",\"<script>\",\"none\",\"light\"]}")]
    [InlineData("{}")]
    public async Task Bad_quiz_answers_are_rejected(string body)
    {
        var user = await TestUsers.SignedInAsync(api);

        var response = await user.Client.PostAsync("/api/v1/me/taste/quiz", new StringContent(body, System.Text.Encoding.UTF8, "application/json"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public void Every_id_the_quiz_can_produce_exists_in_the_vocabulary()
    {
        using var scope = api.Factory.Services.CreateScope();
        var vocabulary = scope.ServiceProvider.GetRequiredService<INoteVocabulary>();
        var notes = Scentia.Library.Application.TasteQuiz.Groups.Values.SelectMany(g => g.Notes)
            .Concat(Scentia.Library.Application.TasteQuiz.Dislikes.Values.SelectMany(n => n));
        var families = Scentia.Library.Application.TasteQuiz.Groups.Values.SelectMany(g => g.Families);

        Assert.All(notes, n => Assert.True(vocabulary.IsNote(n), n));
        Assert.All(families, f => Assert.True(vocabulary.IsFamily(f), f));
    }
}
