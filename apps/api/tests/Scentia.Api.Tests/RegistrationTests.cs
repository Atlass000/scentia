using System.Net;
using System.Net.Http.Json;
using System.Text.RegularExpressions;
using Scentia.Api.Tests.Support;

namespace Scentia.Api.Tests;

public sealed partial class RegistrationTests(ApiFixture api) : IClassFixture<ApiFixture>
{
    private const string GoodPassword = "correct horse battery staple";
    private readonly HttpClient _client = api.Factory.CreateClient();

    [GeneratedRegex(@"confirm-email\?userId=(?<id>[0-9a-f-]{36})&token=(?<token>[A-Za-z0-9_-]+)")]
    private static partial Regex ConfirmLink();

    private static string NewEmail() => $"user-{Guid.NewGuid():N}@example.test";

    private Task<HttpResponseMessage> RegisterAsync(string email, string name = "Ada") =>
        _client.PostAsJsonAsync("/api/v1/auth/register", new { email, displayName = name, dateOfBirth = "1990-01-01", ageConfirmed = true, termsAccepted = true });

    private Task<HttpResponseMessage> ConfirmAsync(Match link, string password, string? token = null) =>
        _client.PostAsJsonAsync("/api/v1/auth/confirm-email",
            new { userId = link.Groups["id"].Value, token = token ?? link.Groups["token"].Value, password });

    [Fact]
    public async Task Register_sends_a_confirmation_link()
    {
        var email = NewEmail();

        var response = await RegisterAsync(email);

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        var mail = Assert.Single(api.Mail.SentTo(email));
        Assert.Matches(ConfirmLink(), mail.TextBody);
        Assert.Contains("https://app.test/confirm-email?userId=", mail.TextBody, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Link_with_a_password_confirms_the_address_and_cannot_be_used_twice()
    {
        var email = NewEmail();
        await RegisterAsync(email);
        var link = ConfirmLink().Match(Assert.Single(api.Mail.SentTo(email)).TextBody);

        var first = await ConfirmAsync(link, GoodPassword);
        var second = await ConfirmAsync(link, GoodPassword);

        Assert.Equal(HttpStatusCode.NoContent, first.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, second.StatusCode);
    }

    [Fact]
    public async Task Wrong_token_and_unknown_user_get_the_same_answer()
    {
        var email = NewEmail();
        await RegisterAsync(email);
        var link = ConfirmLink().Match(Assert.Single(api.Mail.SentTo(email)).TextBody);

        var wrongToken = await ConfirmAsync(link, GoodPassword, token: "AAAA");
        var unknownUser = await _client.PostAsJsonAsync("/api/v1/auth/confirm-email",
            new { userId = Guid.NewGuid(), token = link.Groups["token"].Value, password = GoodPassword });

        Assert.Equal(HttpStatusCode.BadRequest, wrongToken.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, unknownUser.StatusCode);
        // Identical apart from the per-request trace id.
        Assert.Equal(await TitleAsync(wrongToken), await TitleAsync(unknownUser));
    }

    private static async Task<string?> TitleAsync(HttpResponseMessage response)
    {
        var problem = await response.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>();
        return problem.GetProperty("title").GetString();
    }

    [Fact]
    public async Task Existing_confirmed_address_gets_the_same_response_and_a_notice_instead_of_a_link()
    {
        var email = NewEmail();
        var fresh = await RegisterAsync(email);
        var link = ConfirmLink().Match(Assert.Single(api.Mail.SentTo(email)).TextBody);
        await ConfirmAsync(link, GoodPassword);

        var again = await RegisterAsync(email);

        Assert.Equal(fresh.StatusCode, again.StatusCode);
        Assert.Equal(await fresh.Content.ReadAsStringAsync(), await again.Content.ReadAsStringAsync());
        var mails = api.Mail.SentTo(email);
        Assert.Equal(2, mails.Count);
        Assert.DoesNotMatch(ConfirmLink(), mails[1].TextBody);
    }

    [Theory]
    [InlineData("short")]
    [InlineData("elevenchars")]
    [InlineData("password1234")]
    public async Task Weak_password_is_refused_without_using_up_the_link(string weak)
    {
        var email = NewEmail();
        await RegisterAsync(email);
        var link = ConfirmLink().Match(Assert.Single(api.Mail.SentTo(email)).TextBody);

        var rejected = await ConfirmAsync(link, weak);
        var accepted = await ConfirmAsync(link, GoodPassword);

        Assert.Equal(HttpStatusCode.BadRequest, rejected.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, accepted.StatusCode);
    }

    [Theory]
    [InlineData("not-an-email")]
    [InlineData("")]
    [InlineData("a@b.test\r\nBcc: attacker@example.test")]
    public async Task Invalid_email_is_rejected(string email)
    {
        var response = await RegisterAsync(email);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Oversized_password_is_rejected_before_hashing()
    {
        var email = NewEmail();
        await RegisterAsync(email);
        var link = ConfirmLink().Match(Assert.Single(api.Mail.SentTo(email)).TextBody);

        var response = await ConfirmAsync(link, new string('x', 129));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Extra_json_fields_are_ignored_not_mass_assigned()
    {
        var email = NewEmail();

        var response = await _client.PostAsJsonAsync("/api/v1/auth/register", new
        {
            email,
            displayName = "Mallory",
            dateOfBirth = "1990-01-01",
            ageConfirmed = true,
            termsAccepted = true,
            password = "attacker chosen password",
            emailConfirmed = true,
            lockoutEnabled = false,
            role = "admin",
        });

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        // Still has to confirm through the e-mailed link, and cannot sign in without a password.
        Assert.Single(api.Mail.SentTo(email));
        var login = await _client.PostAsJsonAsync("/api/v1/auth/login", new { email, password = "attacker chosen password" });
        Assert.Equal(HttpStatusCode.Unauthorized, login.StatusCode);
    }

    [Fact]
    public async Task Sign_up_without_the_adult_declaration_the_terms_or_a_valid_birth_date_is_refused()
    {
        async Task<HttpStatusCode> Try(object body) =>
            (await _client.PostAsJsonAsync("/api/v1/auth/register", body)).StatusCode;

        var email = NewEmail();
        var ok = new { email, displayName = "Ada", dateOfBirth = "1990-01-01", ageConfirmed = true, termsAccepted = true };
        Assert.Equal(HttpStatusCode.Accepted, await Try(ok));

        Assert.Equal(HttpStatusCode.BadRequest, await Try(new { email = NewEmail(), displayName = "Ada", dateOfBirth = "1990-01-01", ageConfirmed = false, termsAccepted = true }));
        Assert.Equal(HttpStatusCode.BadRequest, await Try(new { email = NewEmail(), displayName = "Ada", dateOfBirth = "1990-01-01", ageConfirmed = true, termsAccepted = false }));
        Assert.Equal(HttpStatusCode.BadRequest, await Try(new { email = NewEmail(), displayName = "Ada", ageConfirmed = true, termsAccepted = true }));
        Assert.Equal(HttpStatusCode.BadRequest, await Try(new { email = NewEmail(), displayName = "Ada", dateOfBirth = "not a date", ageConfirmed = true, termsAccepted = true }));
        Assert.Equal(HttpStatusCode.BadRequest, await Try(new { email = NewEmail(), displayName = "Ada", dateOfBirth = "2999-01-01", ageConfirmed = true, termsAccepted = true }));
        var minor = DateTime.UtcNow.AddYears(-17).ToString("yyyy-MM-dd");
        Assert.Equal(HttpStatusCode.BadRequest, await Try(new { email = NewEmail(), displayName = "Kid", dateOfBirth = minor, ageConfirmed = true, termsAccepted = true }));
    }

    [Fact]
    public void Age_check_counts_the_exact_eighteenth_birthday()
    {
        var today = new DateOnly(2026, 12, 10);
        Assert.True(Scentia.Identity.Api.AuthEndpoints.IsAdult(new DateOnly(2008, 12, 10), today));
        Assert.False(Scentia.Identity.Api.AuthEndpoints.IsAdult(new DateOnly(2008, 12, 11), today));
        Assert.True(Scentia.Identity.Api.AuthEndpoints.IsAdult(new DateOnly(2000, 2, 29), today));
    }
}
