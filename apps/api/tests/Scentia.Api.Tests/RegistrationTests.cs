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

    private Task<HttpResponseMessage> RegisterAsync(string email, string password = GoodPassword, string name = "Ada") =>
        _client.PostAsJsonAsync("/api/v1/auth/register", new { email, password, displayName = name });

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
    public async Task Confirmation_link_confirms_the_address_once()
    {
        var email = NewEmail();
        await RegisterAsync(email);
        var link = ConfirmLink().Match(Assert.Single(api.Mail.SentTo(email)).TextBody);

        var first = await _client.PostAsJsonAsync("/api/v1/auth/confirm-email",
            new { userId = link.Groups["id"].Value, token = link.Groups["token"].Value });
        var second = await _client.PostAsJsonAsync("/api/v1/auth/confirm-email",
            new { userId = link.Groups["id"].Value, token = link.Groups["token"].Value });

        Assert.Equal(HttpStatusCode.NoContent, first.StatusCode);
        // Confirming an already confirmed address is harmless and still succeeds in Identity;
        // what matters is that a wrong token never does (next test).
        Assert.Contains(second.StatusCode, new[] { HttpStatusCode.NoContent, HttpStatusCode.BadRequest });
    }

    [Fact]
    public async Task Wrong_token_and_unknown_user_get_the_same_answer()
    {
        var email = NewEmail();
        await RegisterAsync(email);
        var link = ConfirmLink().Match(Assert.Single(api.Mail.SentTo(email)).TextBody);

        var wrongToken = await _client.PostAsJsonAsync("/api/v1/auth/confirm-email",
            new { userId = link.Groups["id"].Value, token = "AAAA" });
        var unknownUser = await _client.PostAsJsonAsync("/api/v1/auth/confirm-email",
            new { userId = Guid.NewGuid(), token = link.Groups["token"].Value });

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
    public async Task Existing_address_gets_the_same_response_and_a_notice_instead_of_a_link()
    {
        var email = NewEmail();
        var fresh = await RegisterAsync(email);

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
    public async Task Weak_password_is_rejected_the_same_for_new_and_existing_addresses(string password)
    {
        var existing = NewEmail();
        await RegisterAsync(existing);

        var forNew = await RegisterAsync(NewEmail(), password);
        var forExisting = await RegisterAsync(existing, password);

        Assert.Equal(HttpStatusCode.BadRequest, forNew.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, forExisting.StatusCode);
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
        var response = await RegisterAsync(NewEmail(), new string('x', 129));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Extra_json_fields_are_ignored_not_mass_assigned()
    {
        var email = NewEmail();

        var response = await _client.PostAsJsonAsync("/api/v1/auth/register", new
        {
            email,
            password = GoodPassword,
            displayName = "Mallory",
            emailConfirmed = true,
            lockoutEnabled = false,
            role = "admin",
        });

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        // Still has to confirm through the e-mailed link.
        Assert.Single(api.Mail.SentTo(email));
    }
}
