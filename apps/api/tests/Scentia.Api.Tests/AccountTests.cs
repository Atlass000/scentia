using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Scentia.Api.Tests.Support;
using Scentia.Identity.Infrastructure;

namespace Scentia.Api.Tests;

public sealed partial class AccountTests(ApiFixture api) : IClassFixture<ApiFixture>
{
    private const string Password = "correct horse battery staple";
    private const string NewPassword = "another long passphrase here";

    [GeneratedRegex(@"confirm-email\?userId=(?<id>[0-9a-f-]{36})&token=(?<token>[A-Za-z0-9_-]+)")]
    private static partial Regex ConfirmLink();

    [GeneratedRegex(@"reset-password\?userId=(?<id>[0-9a-f-]{36})&token=(?<token>[A-Za-z0-9_-]+)")]
    private static partial Regex ResetLink();

    private HttpClient NewClient()
    {
        var client = api.Factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            HandleCookies = true,
        });
        client.DefaultRequestHeaders.Add("Origin", "https://app.test");
        return client;
    }

    private async Task<string> ConfirmedUserAsync()
    {
        var email = $"user-{Guid.NewGuid():N}@example.test";
        var client = NewClient();
        await client.PostAsJsonAsync("/api/v1/auth/register", new { email, displayName = "Ada", dateOfBirth = "1990-01-01", ageConfirmed = true, termsAccepted = true });
        var link = ConfirmLink().Match(Assert.Single(api.Mail.SentTo(email)).TextBody);
        await client.PostAsJsonAsync("/api/v1/auth/confirm-email",
            new { userId = link.Groups["id"].Value, token = link.Groups["token"].Value, password = Password });
        return email;
    }

    private static Task<HttpResponseMessage> LoginAsync(HttpClient c, string email, string password) =>
        c.PostAsJsonAsync("/api/v1/auth/login", new { email, password });

    private Match ResetMailFor(string email) =>
        ResetLink().Match(api.Mail.SentTo(email).Last(m => m.Subject.Contains("Reset", StringComparison.Ordinal)).TextBody);

    [Fact]
    public async Task Forgot_password_answers_the_same_for_known_and_unknown_addresses()
    {
        var email = await ConfirmedUserAsync();
        var client = NewClient();

        var known = await client.PostAsJsonAsync("/api/v1/auth/forgot-password", new { email });
        var unknown = await client.PostAsJsonAsync("/api/v1/auth/forgot-password", new { email = "nobody-" + email });

        Assert.Equal(HttpStatusCode.Accepted, known.StatusCode);
        Assert.Equal(HttpStatusCode.Accepted, unknown.StatusCode);
        Assert.Equal(await known.Content.ReadAsStringAsync(), await unknown.Content.ReadAsStringAsync());
        Assert.True(ResetMailFor(email).Success);
        Assert.Empty(api.Mail.SentTo("nobody-" + email));
    }

    [Fact]
    public async Task Reset_link_sets_a_new_password_once_and_old_password_stops_working()
    {
        var email = await ConfirmedUserAsync();
        var client = NewClient();
        await client.PostAsJsonAsync("/api/v1/auth/forgot-password", new { email });
        var link = ResetMailFor(email);
        var body = new { userId = link.Groups["id"].Value, token = link.Groups["token"].Value, newPassword = NewPassword };

        var first = await client.PostAsJsonAsync("/api/v1/auth/reset-password", body);
        var reuse = await client.PostAsJsonAsync("/api/v1/auth/reset-password", body);

        Assert.Equal(HttpStatusCode.NoContent, first.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, reuse.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await LoginAsync(client, email, Password)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await LoginAsync(client, email, NewPassword)).StatusCode);
    }

    [Fact]
    public async Task Reset_with_bad_token_or_unknown_user_gets_the_same_answer()
    {
        var email = await ConfirmedUserAsync();
        var client = NewClient();
        await client.PostAsJsonAsync("/api/v1/auth/forgot-password", new { email });
        var link = ResetMailFor(email);

        var badToken = await client.PostAsJsonAsync("/api/v1/auth/reset-password",
            new { userId = link.Groups["id"].Value, token = "AAAA", newPassword = NewPassword });
        var unknown = await client.PostAsJsonAsync("/api/v1/auth/reset-password",
            new { userId = Guid.NewGuid(), token = link.Groups["token"].Value, newPassword = NewPassword });

        Assert.Equal(HttpStatusCode.BadRequest, badToken.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, unknown.StatusCode);
        Assert.Equal(await TitleAsync(badToken), await TitleAsync(unknown));
    }

    [Fact]
    public async Task Reset_rejects_a_weak_password_without_burning_the_link()
    {
        var email = await ConfirmedUserAsync();
        var client = NewClient();
        await client.PostAsJsonAsync("/api/v1/auth/forgot-password", new { email });
        var link = ResetMailFor(email);

        var weak = await client.PostAsJsonAsync("/api/v1/auth/reset-password",
            new { userId = link.Groups["id"].Value, token = link.Groups["token"].Value, newPassword = "password1234" });
        var good = await client.PostAsJsonAsync("/api/v1/auth/reset-password",
            new { userId = link.Groups["id"].Value, token = link.Groups["token"].Value, newPassword = NewPassword });

        Assert.Equal(HttpStatusCode.BadRequest, weak.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, good.StatusCode);
    }

    [Fact]
    public async Task Change_password_keeps_this_session_and_ends_the_others()
    {
        var email = await ConfirmedUserAsync();
        var here = NewClient();
        var elsewhere = NewClient();
        await LoginAsync(here, email, Password);
        await LoginAsync(elsewhere, email, Password);

        var change = await here.PostAsJsonAsync("/api/v1/auth/change-password",
            new { currentPassword = Password, newPassword = NewPassword });

        Assert.Equal(HttpStatusCode.NoContent, change.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await here.GetAsync("/api/v1/me")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await elsewhere.GetAsync("/api/v1/me")).StatusCode);
    }

    [Fact]
    public async Task Change_password_needs_the_current_password_and_a_session()
    {
        var email = await ConfirmedUserAsync();
        var client = NewClient();

        var anonymous = await client.PostAsJsonAsync("/api/v1/auth/change-password",
            new { currentPassword = Password, newPassword = NewPassword });
        await LoginAsync(client, email, Password);
        var wrong = await client.PostAsJsonAsync("/api/v1/auth/change-password",
            new { currentPassword = "not my password at all", newPassword = NewPassword });

        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, wrong.StatusCode);
    }

    [Fact]
    public async Task Delete_account_requires_the_password_then_removes_the_user_and_session()
    {
        var email = await ConfirmedUserAsync();
        var client = NewClient();
        await LoginAsync(client, email, Password);

        var wrong = await DeleteAsync(client, "not my password at all");
        var ok = await DeleteAsync(client, Password);

        Assert.Equal(HttpStatusCode.Forbidden, wrong.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, ok.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/v1/me")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await LoginAsync(NewClient(), email, Password)).StatusCode);

        using var scope = api.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDb>();
        Assert.Contains(db.AuditEvents.ToList(), r => r.Type == "account_deleted");
        Assert.DoesNotContain(db.Users.ToList(), u => u.Email == email);
    }

    private static Task<HttpResponseMessage> DeleteAsync(HttpClient client, string password) =>
        client.SendAsync(new HttpRequestMessage(HttpMethod.Delete, "/api/v1/me")
        {
            Content = JsonContent.Create(new { password }),
        });

    private static async Task<string?> TitleAsync(HttpResponseMessage r) =>
        (await r.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("title").GetString();
}
