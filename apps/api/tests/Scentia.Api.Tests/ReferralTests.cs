using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Scentia.Api.Tests.Support;
using Scentia.Identity.Infrastructure;
using Scentia.Referrals.Domain;
using Scentia.Referrals.Infrastructure;

namespace Scentia.Api.Tests;

public sealed class ReferralRulesTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 10, 12, 0, 0, TimeSpan.Zero);
    private static ReferralCode Code(Guid owner, int uses = 0) => new() { UserId = owner, Code = "ABCD2345", Uses = uses };

    [Theory]
    [InlineData("abcd2345", "ABCD2345")]
    [InlineData(" abcd-2345 ", "ABCD2345")]
    [InlineData("ABCD 2345", "ABCD2345")]
    public void Codes_are_normalised(string raw, string expected) => Assert.Equal(expected, ReferralRules.Normalize(raw));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("SHORT")]
    [InlineData("ABCD23456")]
    [InlineData("ABCD234O")] // letter O is not in the alphabet
    [InlineData("ABCD2341")] // neither is the digit 1
    [InlineData("ABCD'--;")]
    public void Anything_that_cannot_be_a_code_is_refused(string? raw) => Assert.Null(ReferralRules.Normalize(raw));

    [Fact]
    public void Each_rule_has_its_own_reason()
    {
        var me = Guid.NewGuid();
        var other = Guid.NewGuid();
        var fresh = Now.AddDays(-1);
        Assert.Equal(RedeemRejection.NotFound, ReferralRules.Check(me, fresh, false, null, 50, 7, Now));
        Assert.Equal(RedeemRejection.OwnCode, ReferralRules.Check(me, fresh, false, Code(me), 50, 7, Now));
        Assert.Equal(RedeemRejection.AlreadyRedeemed, ReferralRules.Check(me, fresh, true, Code(other), 50, 7, Now));
        Assert.Equal(RedeemRejection.AccountTooOld, ReferralRules.Check(me, Now.AddDays(-8), false, Code(other), 50, 7, Now));
        Assert.Equal(RedeemRejection.AccountTooOld, ReferralRules.Check(me, null, false, Code(other), 50, 7, Now));
        Assert.Equal(RedeemRejection.Exhausted, ReferralRules.Check(me, fresh, false, Code(other, 50), 50, 7, Now));
        Assert.Null(ReferralRules.Check(me, fresh, false, Code(other, 49), 50, 7, Now));
    }

    [Fact]
    public void Grants_extend_from_the_later_of_now_and_the_current_end_and_the_inviter_cap_holds()
    {
        Assert.Equal(Now.AddDays(30), ReferralRules.Extend(null, Now, 30));
        Assert.Equal(Now.AddDays(30), ReferralRules.Extend(Now.AddDays(-5), Now, 30));
        Assert.Equal(Now.AddDays(40), ReferralRules.Extend(Now.AddDays(10), Now, 30));
        Assert.Equal(30, ReferralRules.InviterDays(0, 30, 360));
        Assert.Equal(30, ReferralRules.InviterDays(330, 30, 360));
        Assert.Equal(10, ReferralRules.InviterDays(350, 30, 360));
        Assert.Equal(0, ReferralRules.InviterDays(360, 30, 360));
    }
}

/// <summary>Small limits so one test can use up a code; a search needs no outside source.</summary>
public sealed class ReferralFixture : ApiFixture
{
    protected override IReadOnlyDictionary<string, string?> ExtraConfiguration { get; } = new Dictionary<string, string?>
    {
        ["Referrals:MaxUses"] = "3",
        ["Referrals:InviterCapDays"] = "60",
        ["Library:FreeFavorites"] = "2",
        ["RateLimit:RedeemPerMinute"] = "1000",
    };
}

public sealed class ReferralApiTests(ReferralFixture api) : IClassFixture<ReferralFixture>
{
    private static async Task<JsonElement> Json(HttpResponseMessage r) => (await r.Content.ReadFromJsonAsync<JsonElement>()).Clone();

    private static Task<HttpResponseMessage> Redeem(TestUser u, string code) => u.Client.PostAsJsonAsync("/api/v1/me/referral/redeem", new { code });

    private static Task<JsonElement> View(TestUser u) => u.Client.GetFromJsonAsync<JsonElement>("/api/v1/me/referral").ContinueWith(t => t.Result.Clone());

    private static async Task<string> CodeOf(TestUser u) => (await View(u)).GetProperty("code").GetString()!;

    private static Task Search(TestUser u) => u.Client.GetAsync("/api/v1/fragrances/search?notes=oud");

    private static async Task<string> PlanOf(TestUser u) =>
        (await u.Client.GetFromJsonAsync<JsonElement>("/api/v1/me/usage")).GetProperty("plan").GetString()!;

    [Fact]
    public async Task Referral_endpoints_need_a_signed_in_user()
    {
        var anonymous = api.Factory.CreateClient();
        foreach (var (method, url) in new[] { (HttpMethod.Get, "/api/v1/me/referral"), (HttpMethod.Post, "/api/v1/me/referral/redeem") })
        {
            var response = await anonymous.SendAsync(new HttpRequestMessage(method, url) { Headers = { { "Origin", "https://app.test" } } });
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        }
    }

    [Fact]
    public async Task Every_user_gets_one_stable_random_code_in_the_safe_alphabet()
    {
        var a = await TestUsers.SignedInAsync(api);
        var b = await TestUsers.SignedInAsync(api);
        var codeA = await CodeOf(a);

        Assert.Equal(8, codeA.Length);
        Assert.All(codeA, c => Assert.Contains(c, ReferralRules.Alphabet));
        Assert.Equal(codeA, await CodeOf(a));
        Assert.NotEqual(codeA, await CodeOf(b));
    }

    [Fact]
    public async Task The_reward_for_both_sides_arrives_after_the_new_users_first_search_not_before()
    {
        var inviter = await TestUsers.SignedInAsync(api);
        var friend = await TestUsers.SignedInAsync(api);
        await TestUsers.SeedFragranceAsync(api, "Rewarded", "Reward House");

        var redeem = await Redeem(friend, (await CodeOf(inviter)).ToLowerInvariant());
        Assert.Equal(HttpStatusCode.OK, redeem.StatusCode);
        var view = await Json(redeem);
        Assert.True(view.GetProperty("redeemed").GetBoolean());
        Assert.True(view.GetProperty("rewardPending").GetBoolean());
        Assert.Equal("free", await PlanOf(friend));
        Assert.Equal("free", await PlanOf(inviter));

        await Search(friend);

        Assert.Equal("premium", await PlanOf(friend));
        Assert.Equal("premium", await PlanOf(inviter));
        var after = await View(friend);
        Assert.False(after.GetProperty("rewardPending").GetBoolean());
        Assert.NotEqual(JsonValueKind.Null, after.GetProperty("grantEndsAt").ValueKind);
        Assert.Equal(1, (await View(inviter)).GetProperty("uses").GetInt32());
        Assert.Equal(30, (await View(inviter)).GetProperty("earnedDays").GetInt32());

        await Search(friend); // a second search pays nothing more
        Assert.Equal(30, (await View(inviter)).GetProperty("earnedDays").GetInt32());
    }

    [Fact]
    public async Task Parallel_first_searches_pay_the_reward_only_once()
    {
        var inviter = await TestUsers.SignedInAsync(api);
        var friend = await TestUsers.SignedInAsync(api);
        await TestUsers.SeedFragranceAsync(api, "Once", "Once House");
        await Redeem(friend, await CodeOf(inviter));

        await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Search(friend)));

        Assert.Equal(30, (await View(inviter)).GetProperty("earnedDays").GetInt32());
        var ends = (await View(friend)).GetProperty("grantEndsAt").GetDateTimeOffset();
        Assert.InRange(ends, DateTimeOffset.UtcNow.AddDays(29), DateTimeOffset.UtcNow.AddDays(31));
    }

    [Fact]
    public async Task Every_rejection_has_its_status_and_nothing_is_granted()
    {
        var inviter = await TestUsers.SignedInAsync(api);
        var friend = await TestUsers.SignedInAsync(api);
        var code = await CodeOf(inviter);

        Assert.Equal(HttpStatusCode.NotFound, (await Redeem(friend, "ZZZZ9999")).StatusCode); // unknown
        Assert.Equal(HttpStatusCode.NotFound, (await Redeem(friend, "not a code")).StatusCode); // malformed looks the same
        Assert.Equal(HttpStatusCode.NotFound, (await Redeem(friend, "' OR 1=1 --")).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await Redeem(inviter, code)).StatusCode); // own code

        Assert.Equal(HttpStatusCode.OK, (await Redeem(friend, code)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await Redeem(friend, code)).StatusCode); // twice
        var other = await TestUsers.SignedInAsync(api);
        Assert.Equal(HttpStatusCode.Conflict, (await Redeem(friend, await CodeOf(other))).StatusCode); // a second code

        Assert.Equal(1, (await View(inviter)).GetProperty("uses").GetInt32());
        Assert.Equal("free", await PlanOf(inviter));
    }

    [Fact]
    public async Task An_account_older_than_seven_days_cannot_redeem()
    {
        var inviter = await TestUsers.SignedInAsync(api);
        var old = await TestUsers.SignedInAsync(api);
        await using (var scope = api.Factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<IdentityDb>();
            await db.Users.Where(u => u.Id == old.Id).ExecuteUpdateAsync(s => s.SetProperty(u => u.CreatedAt, DateTimeOffset.UtcNow.AddDays(-8)));
        }

        Assert.False((await View(old)).GetProperty("canRedeem").GetBoolean());
        Assert.Equal(HttpStatusCode.Conflict, (await Redeem(old, await CodeOf(inviter))).StatusCode);
    }

    [Fact]
    public async Task A_code_with_one_slot_left_goes_to_exactly_one_of_many_parallel_redeemers()
    {
        var inviter = await TestUsers.SignedInAsync(api);
        var code = await CodeOf(inviter);
        var friends = new List<TestUser>();
        for (var i = 0; i < 3; i++)
        {
            var f = await TestUsers.SignedInAsync(api);
            Assert.Equal(HttpStatusCode.OK, (await Redeem(f, code)).StatusCode); // max uses is 3 in this fixture
            friends.Add(f);
        }

        var late = new List<TestUser>();
        for (var i = 0; i < 6; i++) late.Add(await TestUsers.SignedInAsync(api));
        var results = await Task.WhenAll(late.Select(u => Redeem(u, code)));

        Assert.All(results, r => Assert.Equal(HttpStatusCode.Conflict, r.StatusCode)); // exhausted
        Assert.Equal(3, (await View(inviter)).GetProperty("uses").GetInt32());
    }

    [Fact]
    public async Task Parallel_redeems_of_the_last_slot_give_it_to_exactly_one()
    {
        var inviter = await TestUsers.SignedInAsync(api);
        var code = await CodeOf(inviter);
        for (var i = 0; i < 2; i++) await Redeem(await TestUsers.SignedInAsync(api), code);
        var racers = new List<TestUser>();
        for (var i = 0; i < 8; i++) racers.Add(await TestUsers.SignedInAsync(api));

        var results = await Task.WhenAll(racers.Select(u => Redeem(u, code)));

        Assert.Equal(1, results.Count(r => r.StatusCode == HttpStatusCode.OK));
        Assert.Equal(7, results.Count(r => r.StatusCode == HttpStatusCode.Conflict));
        Assert.Equal(3, (await View(inviter)).GetProperty("uses").GetInt32());
    }

    [Fact]
    public async Task The_inviter_cap_stops_inviter_rewards_but_new_users_still_get_theirs()
    {
        var inviter = await TestUsers.SignedInAsync(api); // cap is 60 days here: two friends
        await TestUsers.SeedFragranceAsync(api, "Cap", "Cap House");
        var code = await CodeOf(inviter);
        var friends = new List<TestUser>();
        for (var i = 0; i < 3; i++)
        {
            var f = await TestUsers.SignedInAsync(api);
            await Redeem(f, code);
            await Search(f);
            friends.Add(f);
        }

        Assert.Equal(60, (await View(inviter)).GetProperty("earnedDays").GetInt32());
        Assert.All(friends, f => Assert.Equal("premium", PlanOf(f).Result));
    }

    [Fact]
    public async Task A_paying_user_keeps_the_better_plan_and_a_grant_never_downgrades()
    {
        var friend = await TestUsers.SignedInAsync(api);
        var inviter = await TestUsers.SignedInAsync(api);
        await Redeem(friend, await CodeOf(inviter));
        await Search(friend);
        Assert.Equal("premium", await PlanOf(friend));

        await using var scope = api.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ReferralsDb>();
        await db.Grants.Where(g => g.UserId == friend.Id).ExecuteUpdateAsync(s => s.SetProperty(g => g.EndsAt, DateTimeOffset.UtcNow.AddDays(-1)));

        Assert.Equal("free", await PlanOf(friend)); // expired grant means the plan underneath
    }

    [Fact]
    public async Task Export_lists_the_referral_data_and_deleting_the_account_erases_it_without_touching_others()
    {
        var inviter = await TestUsers.SignedInAsync(api);
        var friend = await TestUsers.SignedInAsync(api);
        await TestUsers.SeedFragranceAsync(api, "Erase", "Erase House");
        await CodeOf(inviter);
        await Redeem(friend, await CodeOf(inviter));
        await Search(friend);

        var export = JsonDocument.Parse(await (await inviter.Client.GetAsync("/api/v1/me/export")).Content.ReadAsStringAsync()).RootElement;
        Assert.Equal(1, export.GetProperty("referrals").GetProperty("code").GetProperty("uses").GetInt32());

        var delete = await inviter.Client.SendAsync(new HttpRequestMessage(HttpMethod.Delete, "/api/v1/me") { Content = JsonContent.Create(new { password = inviter.Password }) });
        Assert.Equal(HttpStatusCode.NoContent, delete.StatusCode);

        await using var scope = api.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ReferralsDb>();
        Assert.Empty(db.Codes.Where(c => c.UserId == inviter.Id));
        Assert.Empty(db.Grants.Where(g => g.UserId == inviter.Id));
        Assert.Empty(db.Redemptions.Where(r => r.CodeUserId == inviter.Id)); // the link to the deleted inviter is cut
        Assert.Single(db.Redemptions.Where(r => r.RedeemerId == friend.Id));
        Assert.Single(db.Grants.Where(g => g.UserId == friend.Id));
    }

    [Fact]
    public async Task Exporting_data_never_creates_a_code()
    {
        var user = await TestUsers.SignedInAsync(api);

        var export = await user.Client.GetAsync("/api/v1/me/export");
        Assert.Equal(HttpStatusCode.OK, export.StatusCode);

        await using var scope = api.Factory.Services.CreateAsyncScope();
        Assert.Empty(scope.ServiceProvider.GetRequiredService<ReferralsDb>().Codes.Where(c => c.UserId == user.Id));
    }

    [Fact]
    public async Task Referral_answers_are_never_cacheable()
    {
        var user = await TestUsers.SignedInAsync(api);
        var response = await user.Client.GetAsync("/api/v1/me/referral");

        Assert.Contains("no-store", response.Headers.CacheControl?.ToString());
    }
}

public sealed class RedeemFloodFixture : ApiFixture
{
    protected override IReadOnlyDictionary<string, string?> ExtraConfiguration { get; } = new Dictionary<string, string?>
    {
        ["RateLimit:RedeemPerMinute"] = "5",
    };
}

public sealed class RedeemFloodTests(RedeemFloodFixture api) : IClassFixture<RedeemFloodFixture>
{
    [Fact]
    public async Task Guessing_codes_is_cut_off_by_a_strict_rate_limit()
    {
        var user = await TestUsers.SignedInAsync(api);
        var statuses = new List<HttpStatusCode>();
        for (var i = 0; i < 12; i++) statuses.Add((await user.Client.PostAsJsonAsync("/api/v1/me/referral/redeem", new { code = "ABCD2345" })).StatusCode);

        Assert.Equal(5, statuses.Count(s => s == HttpStatusCode.NotFound));
        Assert.Equal(7, statuses.Count(s => s == HttpStatusCode.TooManyRequests));
    }
}
