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

/// <summary>Same API, but with the real rule: nobody gets a session on a password alone.</summary>
public sealed class TwoFactorFixture : ApiFixture
{
    protected override IReadOnlyDictionary<string, string?> ExtraConfiguration { get; } =
        new Dictionary<string, string?> { ["Security:TwoFactor:Required"] = "true" };
}

public sealed partial class TwoFactorTests(TwoFactorFixture api) : IClassFixture<TwoFactorFixture>
{
    private const string Password = "correct horse battery staple";

    [GeneratedRegex(@"confirm-email\?userId=(?<id>[0-9a-f-]{36})&token=(?<token>[A-Za-z0-9_-]+)")]
    private static partial Regex ConfirmLink();

    private sealed record Account(HttpClient Client, string Email);

    private async Task<Account> ConfirmedAccountAsync()
    {
        var email = $"user-{Guid.NewGuid():N}@example.test";
        var client = TestUsers.NewClient(api);
        await client.PostAsJsonAsync("/api/v1/auth/register",
            new { email, displayName = "Ada", dateOfBirth = "1990-01-01", ageConfirmed = true, termsAccepted = true });
        var link = ConfirmLink().Match(api.Mail.SentTo(email).Single().TextBody);
        await client.PostAsJsonAsync("/api/v1/auth/confirm-email",
            new { userId = link.Groups["id"].Value, token = link.Groups["token"].Value, password = Password });
        return new Account(client, email);
    }

    private static Task<HttpResponseMessage> Login(Account a) =>
        a.Client.PostAsJsonAsync("/api/v1/auth/login", new { email = a.Email, password = Password });

    private static async Task<string> StateAsync(HttpResponseMessage login) =>
        (await login.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("twoFactor").GetString()!;

    private static string KeyOf(JsonElement setup) => setup.GetProperty("sharedKey").GetString()!.Replace(" ", "");

    private static string CodeNow(string key) => Totp.CodeFor(key, Totp.StepOf(DateTimeOffset.UtcNow));

    /// <summary>Confirms, signs in with the password, enrols an authenticator and ends up signed in.</summary>
    private async Task<(Account Account, string Key, List<string> Recovery)> EnrolledAsync()
    {
        var a = await ConfirmedAccountAsync();
        Assert.Equal("setup", await StateAsync(await Login(a)));
        var setup = await (await a.Client.PostAsync("/api/v1/auth/two-factor/setup", null)).Content.ReadFromJsonAsync<JsonElement>();
        var key = KeyOf(setup);
        var enabled = await a.Client.PostAsJsonAsync("/api/v1/auth/two-factor/enable", new { code = CodeNow(key) });
        Assert.Equal(HttpStatusCode.OK, enabled.StatusCode);
        var recovery = (await enabled.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("recoveryCodes").EnumerateArray().Select(e => e.GetString()!).ToList();
        return (a, key, recovery);
    }

    [Fact]
    public async Task A_password_alone_never_opens_a_session()
    {
        var a = await ConfirmedAccountAsync();

        var login = await Login(a);
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        Assert.Equal("setup", await StateAsync(login));

        foreach (var url in new[] { "/api/v1/me", "/api/v1/me/favorites", "/api/v1/me/subscription", "/api/v1/me/export", "/api/v1/admin/whoami" })
        {
            Assert.Equal(HttpStatusCode.Unauthorized, (await a.Client.GetAsync(url)).StatusCode);
        }
    }

    [Fact]
    public async Task The_pending_step_endpoints_need_the_pending_cookie()
    {
        var stranger = TestUsers.NewClient(api);
        Assert.Equal(HttpStatusCode.Unauthorized, (await stranger.GetAsync("/api/v1/auth/two-factor")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await stranger.PostAsync("/api/v1/auth/two-factor/setup", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await stranger.PostAsJsonAsync("/api/v1/auth/two-factor/verify", new { code = "123456" })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await stranger.PostAsJsonAsync("/api/v1/auth/two-factor/enable", new { code = "123456" })).StatusCode);
    }

    [Fact]
    public async Task Setting_up_requires_a_correct_first_code_and_then_signs_the_user_in()
    {
        var a = await ConfirmedAccountAsync();
        await Login(a);
        var setup = await (await a.Client.PostAsync("/api/v1/auth/two-factor/setup", null)).Content.ReadFromJsonAsync<JsonElement>();
        Assert.StartsWith("otpauth://totp/Scentia:", setup.GetProperty("otpAuthUri").GetString());
        var key = KeyOf(setup);

        var wrong = await a.Client.PostAsJsonAsync("/api/v1/auth/two-factor/enable", new { code = "000000" == CodeNow(key) ? "111111" : "000000" });
        Assert.Equal(HttpStatusCode.Unauthorized, wrong.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await a.Client.GetAsync("/api/v1/me")).StatusCode);

        var ok = await a.Client.PostAsJsonAsync("/api/v1/auth/two-factor/enable", new { code = CodeNow(key) });
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        var body = await ok.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(10, body.GetProperty("recoveryCodes").GetArrayLength());
        Assert.Equal(HttpStatusCode.OK, (await a.Client.GetAsync("/api/v1/me")).StatusCode);

        // Once set up it cannot be started over from the pending step.
        await a.Client.PostAsync("/api/v1/auth/logout", null);
        Assert.Equal("verify", await StateAsync(await Login(a)));
        Assert.Equal(HttpStatusCode.Conflict, (await a.Client.PostAsync("/api/v1/auth/two-factor/setup", null)).StatusCode);
    }

    [Fact]
    public async Task The_secret_is_stored_encrypted_and_recovery_codes_only_as_hashes()
    {
        var (a, key, recovery) = await EnrolledAsync();
        await using var scope = api.Factory.Services.CreateAsyncScope();
        var user = (await scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>().FindByEmailAsync(a.Email))!;
        Assert.DoesNotContain(key, user.TotpSecret);
        var db = scope.ServiceProvider.GetRequiredService<Scentia.Identity.Infrastructure.IdentityDb>();
        var hashes = db.RecoveryCodes.Where(c => c.UserId == user.Id).Select(c => c.CodeHash).ToList();
        Assert.Equal(10, hashes.Count);
        Assert.All(recovery, code => Assert.DoesNotContain(hashes, h => h.Contains(code.Replace("-", ""), StringComparison.OrdinalIgnoreCase)));
        Assert.Contains(TwoFactorService.HashRecoveryCode(recovery[0]), hashes);
    }

    [Fact]
    public async Task Signing_in_needs_the_password_then_a_code_and_a_code_works_only_once()
    {
        var (a, key, _) = await EnrolledAsync();
        await a.Client.PostAsync("/api/v1/auth/logout", null);

        Assert.Equal("verify", await StateAsync(await Login(a)));
        Assert.Equal(HttpStatusCode.Unauthorized, (await a.Client.GetAsync("/api/v1/me")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await a.Client.PostAsJsonAsync("/api/v1/auth/two-factor/verify", new { code = "abcdef" })).StatusCode);

        var code = CodeNow(key);
        // The enrolment already used the current step; the next step's code is the first one that can still be accepted.
        var next = Totp.CodeFor(key, Totp.StepOf(DateTimeOffset.UtcNow) + 1);
        var first = await a.Client.PostAsJsonAsync("/api/v1/auth/two-factor/verify", new { code = next });
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await a.Client.GetAsync("/api/v1/me")).StatusCode);

        await a.Client.PostAsync("/api/v1/auth/logout", null);
        await Login(a);
        Assert.Equal(HttpStatusCode.Unauthorized, (await a.Client.PostAsJsonAsync("/api/v1/auth/two-factor/verify", new { code = next })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await a.Client.PostAsJsonAsync("/api/v1/auth/two-factor/verify", new { code })).StatusCode);
    }

    [Fact]
    public async Task A_recovery_code_signs_in_once_and_the_owner_is_told()
    {
        var (a, _, recovery) = await EnrolledAsync();
        await a.Client.PostAsync("/api/v1/auth/logout", null);

        await Login(a);
        var spaced = recovery[0].ToLowerInvariant().Replace("-", " ");
        Assert.Equal(HttpStatusCode.OK, (await a.Client.PostAsJsonAsync("/api/v1/auth/two-factor/verify", new { recoveryCode = spaced })).StatusCode);
        Assert.Contains(api.Mail.SentTo(a.Email), m => m.Subject.Contains("recovery code was used"));

        await a.Client.PostAsync("/api/v1/auth/logout", null);
        await Login(a);
        Assert.Equal(HttpStatusCode.Unauthorized, (await a.Client.PostAsJsonAsync("/api/v1/auth/two-factor/verify", new { recoveryCode = recovery[0] })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await a.Client.PostAsJsonAsync("/api/v1/auth/two-factor/verify", new { recoveryCode = recovery[1] })).StatusCode);
    }

    [Fact]
    public async Task Guessing_codes_locks_the_account_even_for_the_right_code()
    {
        var (a, key, _) = await EnrolledAsync();
        await a.Client.PostAsync("/api/v1/auth/logout", null);
        await Login(a);

        for (var i = 0; i < 5; i++)
        {
            Assert.Equal(HttpStatusCode.Unauthorized, (await a.Client.PostAsJsonAsync("/api/v1/auth/two-factor/verify", new { code = "00000" + i })).StatusCode);
        }

        var next = Totp.CodeFor(key, Totp.StepOf(DateTimeOffset.UtcNow) + 1);
        Assert.Equal(HttpStatusCode.Unauthorized, (await a.Client.PostAsJsonAsync("/api/v1/auth/two-factor/verify", new { code = next })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await a.Client.GetAsync("/api/v1/me")).StatusCode);
    }

    [Fact]
    public async Task New_recovery_codes_need_the_password_and_replace_the_old_ones()
    {
        var (a, _, recovery) = await EnrolledAsync();

        Assert.Equal(HttpStatusCode.BadRequest, (await a.Client.PostAsJsonAsync("/api/v1/me/two-factor/recovery-codes", new { password = "wrong password here" })).StatusCode);
        var fresh = await a.Client.PostAsJsonAsync("/api/v1/me/two-factor/recovery-codes", new { password = Password });
        Assert.Equal(HttpStatusCode.OK, fresh.StatusCode);
        var newCodes = (await fresh.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("recoveryCodes").EnumerateArray().Select(e => e.GetString()!).ToList();
        Assert.Empty(newCodes.Intersect(recovery));

        await a.Client.PostAsync("/api/v1/auth/logout", null);
        await Login(a);
        Assert.Equal(HttpStatusCode.Unauthorized, (await a.Client.PostAsJsonAsync("/api/v1/auth/two-factor/verify", new { recoveryCode = recovery[0] })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await a.Client.PostAsJsonAsync("/api/v1/auth/two-factor/verify", new { recoveryCode = newCodes[0] })).StatusCode);
        var status = await a.Client.GetFromJsonAsync<JsonElement>("/api/v1/me/two-factor");
        Assert.True(status.GetProperty("enabled").GetBoolean());
        Assert.Equal(9, status.GetProperty("recoveryCodesLeft").GetInt32());
    }

    [Theory]
    [InlineData(59, "287082")]
    [InlineData(1111111109, "081804")]
    [InlineData(1234567890, "005924")]
    public void Codes_match_the_RFC_6238_test_vectors(long seconds, string expected)
    {
        // The RFC 6238 example key ("12345678901234567890"), built at run time so no secret-looking text sits in the source.
        var seed = Totp.Base32Encode(System.Text.Encoding.ASCII.GetBytes("1234567890" + "1234567890"));
        Assert.Equal(expected, Totp.CodeFor(seed, seconds / 30));
    }

    [Fact]
    public void Old_codes_and_far_off_steps_are_refused()
    {
        var secret = Totp.NewSecret();
        var now = DateTimeOffset.UtcNow;
        var step = Totp.StepOf(now);
        Assert.True(Totp.TryMatch(secret, Totp.CodeFor(secret, step), now, 0, out var matched));
        Assert.Equal(step, matched);
        Assert.False(Totp.TryMatch(secret, Totp.CodeFor(secret, step), now, step, out _));
        Assert.False(Totp.TryMatch(secret, Totp.CodeFor(secret, step - 5), now, 0, out _));
        Assert.False(Totp.TryMatch(secret, "12345", now, 0, out _));
        Assert.False(Totp.TryMatch(secret, null, now, 0, out _));
    }
}
