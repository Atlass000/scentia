using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Scentia.Api.Tests.Support;
using Scentia.Identity.Application;
using Scentia.Identity.Domain;

namespace Scentia.Api.Tests;

public sealed partial class MarketingTests(ApiFixture api) : IClassFixture<ApiFixture>
{
    [GeneratedRegex(@"unsubscribe\?token=(?<t>[A-Za-z0-9_-]+)")]
    private static partial Regex PageLink();

    private async Task<(AppUser User, MailContent Mail)> BuildMailAsync(TestUser user)
    {
        await using var scope = api.Factory.Services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
        var marketing = scope.ServiceProvider.GetRequiredService<MarketingService>();
        var entity = (await users.FindByIdAsync(user.Id.ToString()))!;
        return (entity, marketing.BuildMail(entity, "Launch day", "We are live."));
    }

    private async Task<bool> OptInAsync(TestUser user) =>
        (await user.Client.GetFromJsonAsync<JsonElement>("/api/v1/me/marketing")).GetProperty("optIn").GetBoolean();

    [Fact]
    public async Task Marketing_is_off_by_default_and_the_user_can_switch_it_on_and_off()
    {
        var user = await TestUsers.SignedInAsync(api);
        Assert.False(await OptInAsync(user));

        Assert.Equal(HttpStatusCode.OK, (await user.Client.PutAsJsonAsync("/api/v1/me/marketing", new { optIn = true })).StatusCode);
        Assert.True(await OptInAsync(user));
        Assert.Equal(HttpStatusCode.OK, (await user.Client.PutAsJsonAsync("/api/v1/me/marketing", new { optIn = false })).StatusCode);
        Assert.False(await OptInAsync(user));

        Assert.Equal(HttpStatusCode.BadRequest, (await user.Client.PutAsJsonAsync("/api/v1/me/marketing", new { })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await TestUsers.NewClient(api).GetAsync("/api/v1/me/marketing")).StatusCode);
    }

    [Fact]
    public async Task Every_marketing_mail_carries_an_unsubscribe_link_and_one_click_headers()
    {
        var user = await TestUsers.SignedInAsync(api);
        var (_, mail) = await BuildMailAsync(user);

        Assert.Contains("unsubscribe?token=", mail.TextBody);
        Assert.StartsWith("<https://app.test/api/v1/marketing/unsubscribe?token=", mail.Headers!["List-Unsubscribe"]);
        Assert.Equal("List-Unsubscribe=One-Click", mail.Headers["List-Unsubscribe-Post"]);
    }

    [Fact]
    public async Task The_link_in_a_mail_unsubscribes_without_signing_in_and_can_be_used_twice()
    {
        var user = await TestUsers.SignedInAsync(api);
        await user.Client.PutAsJsonAsync("/api/v1/me/marketing", new { optIn = true });
        var (_, mail) = await BuildMailAsync(user);
        var token = PageLink().Match(mail.TextBody).Groups["t"].Value;

        // Mail providers POST a form without cookies or an Origin header (RFC 8058).
        using var anonymous = api.Factory.CreateClient(new() { BaseAddress = new Uri("https://localhost") });
        var oneClick = await anonymous.PostAsync($"/api/v1/marketing/unsubscribe?token={token}",
            new FormUrlEncodedContent([new("List-Unsubscribe", "One-Click")]));
        Assert.Equal(HttpStatusCode.OK, oneClick.StatusCode);
        Assert.False(await OptInAsync(user));

        var again = await anonymous.PostAsJsonAsync("/api/v1/marketing/unsubscribe", new { token });
        Assert.Equal(HttpStatusCode.OK, again.StatusCode);
    }

    [Fact]
    public async Task Forged_or_damaged_unsubscribe_tokens_change_nothing()
    {
        var user = await TestUsers.SignedInAsync(api);
        var other = await TestUsers.SignedInAsync(api);
        await other.Client.PutAsJsonAsync("/api/v1/me/marketing", new { optIn = true });
        var (_, mail) = await BuildMailAsync(user);
        var token = PageLink().Match(mail.TextBody).Groups["t"].Value;

        using var anonymous = api.Factory.CreateClient(new() { BaseAddress = new Uri("https://localhost") });
        foreach (var bad in new[] { "", "abc", token[..^3] + "xyz", Convert.ToBase64String(other.Id.ToByteArray()).Replace('+', '-').Replace('/', '_').TrimEnd('=') })
        {
            var response = await anonymous.PostAsJsonAsync("/api/v1/marketing/unsubscribe", new { token = bad });
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        }

        Assert.True(await OptInAsync(other));
    }

    [Fact]
    public async Task Only_confirmed_opted_in_accounts_may_receive_marketing()
    {
        var user = await TestUsers.SignedInAsync(api);
        var (entity, _) = await BuildMailAsync(user);
        Assert.False(MarketingService.MayReceiveMarketing(entity));

        await user.Client.PutAsJsonAsync("/api/v1/me/marketing", new { optIn = true });
        var (fresh, _) = await BuildMailAsync(user);
        Assert.True(MarketingService.MayReceiveMarketing(fresh));
    }

    [Fact]
    public async Task Opting_in_at_sign_up_is_recorded_and_exported()
    {
        var email = $"user-{Guid.NewGuid():N}@example.test";
        var client = TestUsers.NewClient(api);
        await client.PostAsJsonAsync("/api/v1/auth/register",
            new { email, displayName = "Ada", dateOfBirth = "1990-01-01", ageConfirmed = true, termsAccepted = true, marketingOptIn = true });
        await using var scope = api.Factory.Services.CreateAsyncScope();
        var user = (await scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>().FindByEmailAsync(email))!;
        Assert.NotNull(user.MarketingConsentAt);
        Assert.NotNull(user.AgeConfirmedAt);
        Assert.Equal(LegalVersions.Terms, user.TermsVersion);
        Assert.Equal(new DateOnly(1990, 1, 1), user.DateOfBirth);
    }
}
