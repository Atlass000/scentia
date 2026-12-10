using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Scentia.Api.Tests.Support;
using Scentia.Identity.Infrastructure;

namespace Scentia.Api.Tests;

/// <summary>
/// Milestone 2 Red Team: each test is an attack that must fail. See docs/SECURITY_GATE.md and the M2 gate report.
/// </summary>
public sealed partial class RedTeamTests(ApiFixture api) : IClassFixture<ApiFixture>
{
    private const string Victim = "victim horse battery staple";
    private const string Attacker = "attacker horse battery staple";

    [GeneratedRegex(@"confirm-email\?userId=(?<id>[0-9a-f-]{36})&token=(?<token>[A-Za-z0-9_-]+)")]
    private static partial Regex ConfirmLink();

    [GeneratedRegex(@"reset-password\?userId=(?<id>[0-9a-f-]{36})&token=(?<token>[A-Za-z0-9_-]+)")]
    private static partial Regex ResetLink();

    private HttpClient NewClient(string origin = "https://app.test")
    {
        var client = api.Factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            HandleCookies = true,
        });
        if (origin.Length > 0)
        {
            client.DefaultRequestHeaders.Add("Origin", origin);
        }

        return client;
    }

    private static string NewEmail() => $"rt-{Guid.NewGuid():N}@example.test";

    // Registers and confirms like the web app does: register, then follow the mailed link and choose the password there.
    private async Task<string> ConfirmedUserAsync(string password = Victim)
    {
        var email = NewEmail();
        var client = NewClient();
        await client.PostAsJsonAsync("/api/v1/auth/register", new { email, displayName = "Ada", dateOfBirth = "1990-01-01", ageConfirmed = true, termsAccepted = true });
        var link = ConfirmLink().Match(api.Mail.SentTo(email).Last().TextBody);
        var confirm = await client.PostAsJsonAsync("/api/v1/auth/confirm-email",
            new { userId = link.Groups["id"].Value, token = link.Groups["token"].Value, password });
        Assert.Equal(HttpStatusCode.NoContent, confirm.StatusCode);
        return email;
    }

    private static Task<HttpResponseMessage> LoginAsync(HttpClient c, string email, string password) =>
        c.PostAsJsonAsync("/api/v1/auth/login", new { email, password });

    // RT-01 (Medium): account pre-hijacking. The attacker registers the victim's address; if the victim then
    // confirms the e-mailed link, the attacker must NOT be able to sign in.
    [Fact]
    public async Task RT01_attacker_who_pre_registers_a_victims_address_gets_no_access()
    {
        var email = NewEmail();
        var attacker = NewClient();
        await attacker.PostAsJsonAsync("/api/v1/auth/register", new { email, displayName = "Mallory", password = Attacker, dateOfBirth = "1990-01-01", ageConfirmed = true, termsAccepted = true });
        var link = ConfirmLink().Match(api.Mail.SentTo(email).Last().TextBody);

        // The victim receives the unsolicited mail and follows it, choosing their own password.
        var victim = NewClient();
        await victim.PostAsJsonAsync("/api/v1/auth/confirm-email",
            new { userId = link.Groups["id"].Value, token = link.Groups["token"].Value, password = Victim });

        Assert.Equal(HttpStatusCode.Unauthorized, (await LoginAsync(attacker, email, Attacker)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await LoginAsync(victim, email, Victim)).StatusCode);
    }

    // RT-02 (Medium): a confirmation link must not be able to set a password on an account that already has one.
    [Fact]
    public async Task RT02_a_replayed_confirmation_link_cannot_take_over_a_confirmed_account()
    {
        var email = NewEmail();
        var client = NewClient();
        await client.PostAsJsonAsync("/api/v1/auth/register", new { email, displayName = "Ada", dateOfBirth = "1990-01-01", ageConfirmed = true, termsAccepted = true });
        var link = ConfirmLink().Match(api.Mail.SentTo(email).Last().TextBody);
        var body = new { userId = link.Groups["id"].Value, token = link.Groups["token"].Value, password = Victim };
        await client.PostAsJsonAsync("/api/v1/auth/confirm-email", body);

        var replay = await client.PostAsJsonAsync("/api/v1/auth/confirm-email",
            new { userId = link.Groups["id"].Value, token = link.Groups["token"].Value, password = Attacker });

        Assert.Equal(HttpStatusCode.BadRequest, replay.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await LoginAsync(NewClient(), email, Attacker)).StatusCode);
    }

    // RT-03: a user who lost the first mail can ask again by registering again, and the old address owner is not locked out.
    [Fact]
    public async Task RT03_registering_again_before_confirming_sends_a_fresh_link()
    {
        var email = NewEmail();
        var client = NewClient();
        await client.PostAsJsonAsync("/api/v1/auth/register", new { email, displayName = "Ada", dateOfBirth = "1990-01-01", ageConfirmed = true, termsAccepted = true });

        await client.PostAsJsonAsync("/api/v1/auth/register", new { email, displayName = "Ada", dateOfBirth = "1990-01-01", ageConfirmed = true, termsAccepted = true });

        Assert.Equal(2, api.Mail.SentTo(email).Count(m => ConfirmLink().IsMatch(m.TextBody)));
    }

    // RT-04: tokens are bound to their user.
    [Fact]
    public async Task RT04_tokens_do_not_work_for_another_user()
    {
        var a = await ConfirmedUserAsync();
        var b = await ConfirmedUserAsync();
        var client = NewClient();
        await client.PostAsJsonAsync("/api/v1/auth/forgot-password", new { email = a });
        await client.PostAsJsonAsync("/api/v1/auth/forgot-password", new { email = b });
        var linkA = ResetLink().Match(api.Mail.SentTo(a).Last().TextBody);
        var linkB = ResetLink().Match(api.Mail.SentTo(b).Last().TextBody);

        var swap = await client.PostAsJsonAsync("/api/v1/auth/reset-password",
            new { userId = linkB.Groups["id"].Value, token = linkA.Groups["token"].Value, newPassword = Attacker });

        Assert.Equal(HttpStatusCode.BadRequest, swap.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await LoginAsync(NewClient(), b, Victim)).StatusCode);
    }

    // RT-05: a reset ends every existing session and an old reset link dies once the password changed.
    [Fact]
    public async Task RT05_reset_kills_sessions_and_a_changed_password_kills_old_links()
    {
        var email = await ConfirmedUserAsync();
        var thief = NewClient();
        await LoginAsync(thief, email, Victim);
        var owner = NewClient();
        await owner.PostAsJsonAsync("/api/v1/auth/forgot-password", new { email });
        var first = ResetLink().Match(api.Mail.SentTo(email).Last().TextBody);
        await owner.PostAsJsonAsync("/api/v1/auth/forgot-password", new { email });
        var second = ResetLink().Match(api.Mail.SentTo(email).Last().TextBody);

        await owner.PostAsJsonAsync("/api/v1/auth/reset-password",
            new { userId = second.Groups["id"].Value, token = second.Groups["token"].Value, newPassword = "brand new passphrase 123" });

        Assert.Equal(HttpStatusCode.Unauthorized, (await thief.GetAsync("/api/v1/me")).StatusCode);
        var reuse = await owner.PostAsJsonAsync("/api/v1/auth/reset-password",
            new { userId = first.Groups["id"].Value, token = first.Groups["token"].Value, newPassword = Attacker });
        Assert.Equal(HttpStatusCode.BadRequest, reuse.StatusCode);
    }

    // RT-06: the session of a deleted account is dead.
    [Fact]
    public async Task RT06_session_cookie_of_a_deleted_account_stops_working()
    {
        var email = await ConfirmedUserAsync();
        var session = NewClient();
        await LoginAsync(session, email, Victim);
        var other = NewClient();
        await LoginAsync(other, email, Victim);

        await session.SendAsync(new HttpRequestMessage(HttpMethod.Delete, "/api/v1/me") { Content = JsonContent.Create(new { password = Victim }) });

        Assert.Equal(HttpStatusCode.Unauthorized, (await other.GetAsync("/api/v1/me")).StatusCode);
    }

    // RT-07 (Medium, privacy): deleting an account must not leave its IP address or browser in the audit log.
    [Fact]
    public async Task RT07_account_deletion_scrubs_personal_data_from_the_audit_log()
    {
        var email = await ConfirmedUserAsync();
        var client = NewClient();
        client.DefaultRequestHeaders.UserAgent.ParseAdd("RedTeamBrowser/1.0");
        await LoginAsync(client, email, Victim);
        var me = await client.GetFromJsonAsync<JsonElement>("/api/v1/me");
        var id = me.GetProperty("id").GetGuid();

        await client.SendAsync(new HttpRequestMessage(HttpMethod.Delete, "/api/v1/me") { Content = JsonContent.Create(new { password = Victim }) });

        using var scope = api.Factory.Services.CreateScope();
        var rows = scope.ServiceProvider.GetRequiredService<IdentityDb>().AuditEvents.Where(e => e.UserId == id).ToList();
        Assert.NotEmpty(rows);
        Assert.All(rows, r =>
        {
            Assert.Null(r.IpAddress);
            Assert.Null(r.UserAgent);
        });
    }

    // RT-08: links in e-mails come from configuration, never from the request's Host header.
    [Fact]
    public async Task RT08_host_header_injection_does_not_change_mailed_links()
    {
        var email = NewEmail();
        var client = NewClient();
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/register")
        {
            Content = JsonContent.Create(new { email, displayName = "Ada", dateOfBirth = "1990-01-01", ageConfirmed = true, termsAccepted = true }),
        };
        request.Headers.Host = "evil.test";
        request.Headers.Add("X-Forwarded-Host", "evil.test");

        await client.SendAsync(request);

        var body = api.Mail.SentTo(email).Single().TextBody;
        Assert.DoesNotContain("evil.test", body, StringComparison.Ordinal);
        Assert.Contains("https://app.test/", body, StringComparison.Ordinal);
    }

    // RT-09: oversized request bodies are refused before they are read.
    [Fact]
    public async Task RT09_huge_request_body_is_rejected()
    {
        var client = NewClient();
        var body = new StringContent("{\"email\":\"" + new string('a', 2_000_000) + "\"}", Encoding.UTF8, "application/json");

        var response = await client.PostAsync("/api/v1/auth/login", body);

        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, response.StatusCode);
    }

    // RT-10: foreign, opaque and missing-scheme origins are refused; no CORS grant is ever given.
    [Theory]
    [InlineData("null")]
    [InlineData("https://app.test.evil.test")]
    [InlineData("http://app.test")]
    public async Task RT10_wrong_origins_are_refused_and_cors_is_closed(string origin)
    {
        var client = NewClient(origin);

        var response = await client.PostAsJsonAsync("/api/v1/auth/forgot-password", new { email = "x@example.test" });

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.False(response.Headers.Contains("Access-Control-Allow-Origin"));
    }

    // RT-11: spoofed forwarding headers cannot be used to dodge the per-client rate limit.
    [Fact]
    public async Task RT11_spoofed_forwarded_for_does_not_bypass_rate_limit()
    {
        await using var limited = new RateLimitedApiFixture();
        await limited.InitializeAsync();
        var client = limited.Factory.CreateClient();
        var statuses = new List<HttpStatusCode>();

        for (var i = 0; i < 8; i++)
        {
            var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/login") { Content = JsonContent.Create(new { email = "a@example.test", password = "x" }) };
            request.Headers.Add("X-Forwarded-For", $"203.0.113.{i}");
            statuses.Add((await client.SendAsync(request)).StatusCode);
        }

        Assert.Contains(HttpStatusCode.TooManyRequests, statuses);
    }

    // RT-12 (Low): password reset links are short-lived.
    [Fact]
    public void RT12_reset_links_live_at_most_one_hour()
    {
        var options = api.Factory.Services.GetRequiredService<IOptionsMonitor<ShortLivedTokenOptions>>().CurrentValue;

        Assert.True(options.TokenLifespan <= TimeSpan.FromHours(1));
    }

    // RT-13: a tampered session cookie is just "not signed in".
    [Fact]
    public async Task RT13_tampered_cookie_is_rejected()
    {
        var email = await ConfirmedUserAsync();
        var login = await LoginAsync(NewClient(), email, Victim);
        var cookie = login.Headers.GetValues("Set-Cookie").First(c => c.StartsWith("__Host-scentia=", StringComparison.Ordinal)).Split(';')[0];
        var value = cookie["__Host-scentia=".Length..];
        var forged = value[..^6] + "AAAAAA";
        var client = NewClient();
        var request = new HttpRequestMessage(HttpMethod.Get, "/api/v1/me");
        request.Headers.Add("Cookie", $"__Host-scentia={forged}");

        var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }
}
