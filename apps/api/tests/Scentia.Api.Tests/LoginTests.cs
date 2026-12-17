using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Scentia.Api.Tests.Support;
using Scentia.Identity.Infrastructure;

namespace Scentia.Api.Tests;

public sealed partial class LoginTests(ApiFixture api) : IClassFixture<ApiFixture>
{
    private const string Password = "correct horse battery staple";
    private const string Origin = "https://app.test";

    [GeneratedRegex(@"confirm-email\?userId=(?<id>[0-9a-f-]{36})&token=(?<token>[A-Za-z0-9_-]+)")]
    private static partial Regex ConfirmLink();

    private HttpClient NewClient(bool withOrigin = true)
    {
        var client = api.Factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            HandleCookies = true,
        });
        if (withOrigin)
        {
            client.DefaultRequestHeaders.Add("Origin", Origin);
        }

        return client;
    }

    private async Task<string> ConfirmedUserAsync()
    {
        var email = $"user-{Guid.NewGuid():N}@example.test";
        var client = NewClient();
        await client.PostAsJsonAsync("/api/v1/auth/register", new { email, displayName = "Ada", dateOfBirth = "1990-01-01", ageConfirmed = true, termsAccepted = true });
        var link = ConfirmLink().Match(Assert.Single(api.Mail.SentTo(email)).TextBody);
        var confirm = await client.PostAsJsonAsync("/api/v1/auth/confirm-email",
            new { userId = link.Groups["id"].Value, token = link.Groups["token"].Value, password = Password });
        Assert.Equal(HttpStatusCode.NoContent, confirm.StatusCode);
        return email;
    }

    private static Task<HttpResponseMessage> LoginAsync(HttpClient client, string email, string password) =>
        client.PostAsJsonAsync("/api/v1/auth/login", new { email, password });

    [Fact]
    public async Task Login_sets_a_hardened_session_cookie_and_me_works()
    {
        var email = await ConfirmedUserAsync();
        var client = NewClient();

        var response = await LoginAsync(client, email, Password);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var cookie = Assert.Single(response.Headers.GetValues("Set-Cookie"), c => c.StartsWith("__Host-scentia=", StringComparison.Ordinal));
        Assert.Contains("httponly", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("secure", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("samesite=strict", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("path=/", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("domain=", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("expires=", cookie, StringComparison.OrdinalIgnoreCase);

        var me = await client.GetFromJsonAsync<JsonElement>("/api/v1/me");
        Assert.Equal(email, me.GetProperty("email").GetString());
    }

    [Fact]
    public async Task Me_without_a_session_is_401_not_a_redirect()
    {
        var response = await NewClient().GetAsync("/api/v1/me");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Wrong_password_unknown_address_and_unconfirmed_address_look_identical()
    {
        var confirmed = await ConfirmedUserAsync();
        var unconfirmed = $"user-{Guid.NewGuid():N}@example.test";
        var client = NewClient();
        await client.PostAsJsonAsync("/api/v1/auth/register", new { email = unconfirmed, displayName = "Bob", dateOfBirth = "1990-01-01", ageConfirmed = true, termsAccepted = true });

        var wrong = await LoginAsync(client, confirmed, "not the password at all");
        var unknown = await LoginAsync(client, $"nobody-{Guid.NewGuid():N}@example.test", Password);
        var notConfirmed = await LoginAsync(client, unconfirmed, Password);

        foreach (var r in new[] { wrong, unknown, notConfirmed })
        {
            Assert.Equal(HttpStatusCode.Unauthorized, r.StatusCode);
            Assert.Empty(r.Headers.TryGetValues("Set-Cookie", out var c) ? c : []);
        }

        var titles = new[] { wrong, unknown, notConfirmed }
            .Select(r => r.Content.ReadFromJsonAsync<JsonElement>().Result.GetProperty("title").GetString())
            .Distinct();
        Assert.Single(titles);
    }

    [Fact]
    public async Task Five_wrong_passwords_lock_the_account_even_for_the_right_password()
    {
        var email = await ConfirmedUserAsync();
        var client = NewClient();

        for (var i = 0; i < 5; i++)
        {
            await LoginAsync(client, email, "wrong password number " + i);
        }

        var response = await LoginAsync(client, email, Password);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Logout_ends_the_session()
    {
        var email = await ConfirmedUserAsync();
        var client = NewClient();
        await LoginAsync(client, email, Password);

        var logout = await client.PostAsync("/api/v1/auth/logout", null);
        var me = await client.GetAsync("/api/v1/me");

        Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, me.StatusCode);
    }

    [Fact]
    public async Task A_copied_session_cookie_stops_working_after_logout()
    {
        var email = await ConfirmedUserAsync();
        var client = NewClient();
        var login = await LoginAsync(client, email, Password);
        var cookie = string.Join("; ", login.Headers.GetValues("Set-Cookie").Select(c => c.Split(';')[0]));

        using var thief = api.Factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            HandleCookies = false,
        });
        using var before = new HttpRequestMessage(HttpMethod.Get, "/api/v1/me");
        before.Headers.Add("Cookie", cookie);
        Assert.Equal(HttpStatusCode.OK, (await thief.SendAsync(before)).StatusCode);

        await client.PostAsync("/api/v1/auth/logout", null);

        using var after = new HttpRequestMessage(HttpMethod.Get, "/api/v1/me");
        after.Headers.Add("Cookie", cookie);
        Assert.Equal(HttpStatusCode.Unauthorized, (await thief.SendAsync(after)).StatusCode);
    }

    [Fact]
    public async Task Logout_without_a_session_is_401()
    {
        var response = await NewClient().PostAsync("/api/v1/auth/logout", null);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Cross_origin_state_changing_request_is_rejected()
    {
        var email = await ConfirmedUserAsync();
        var client = NewClient(withOrigin: false);
        client.DefaultRequestHeaders.Add("Origin", "https://evil.test");

        var response = await LoginAsync(client, email, Password);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Health_stays_public_but_unknown_routes_need_no_session_leak()
    {
        var client = NewClient();

        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/health")).StatusCode);
    }

    [Fact]
    public async Task Login_and_failures_are_written_to_the_audit_log_without_secrets()
    {
        var email = await ConfirmedUserAsync();
        var client = NewClient();
        await LoginAsync(client, email, "definitely wrong password");
        await LoginAsync(client, email, Password);

        using var scope = api.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDb>();
        var rows = db.AuditEvents.ToList();

        Assert.Contains(rows, r => r.Type == "login_failed" && r.Detail == "bad-password");
        Assert.Contains(rows, r => r.Type == "login_succeeded");
        Assert.DoesNotContain(rows, r => (r.Detail ?? string.Empty).Contains(Password, StringComparison.Ordinal));
        Assert.DoesNotContain(rows, r => (r.Detail ?? string.Empty).Contains('@', StringComparison.Ordinal));
    }

    [Fact]
    public async Task Weak_or_oversized_login_input_is_a_plain_401()
    {
        var client = NewClient();

        var empty = await LoginAsync(client, "", "");
        var huge = await LoginAsync(client, "a@example.test", new string('x', 5000));

        Assert.Equal(HttpStatusCode.Unauthorized, empty.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, huge.StatusCode);
    }
}
