using System.Net;
using System.Net.Http.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging.Abstractions;
using Scentia.Api.Tests.Support;
using Scentia.Identity.Application;
using Scentia.Identity.Domain;
using Scentia.Identity.Infrastructure;

namespace Scentia.Api.Tests;

public sealed class BreachedChecker : IBreachedPasswordChecker
{
    public const string Leaked = "leaked-password-example";

    public Task<bool?> IsBreachedAsync(string password, CancellationToken cancellationToken) =>
        Task.FromResult<bool?>(password == Leaked ? true : password == "unknown-lookup-password" ? null : false);
}

public sealed class BreachFixture : ApiFixture
{
    protected override void ConfigureTestServices(IServiceCollection services)
    {
        services.RemoveAll<IBreachedPasswordChecker>();
        services.AddSingleton<IBreachedPasswordChecker, BreachedChecker>();
    }
}

public sealed partial class BreachedPasswordTests(BreachFixture api) : IClassFixture<BreachFixture>
{
    // SHA-1("password") = 5BAA6 1E4C9B93F3F0682250B6CF8331B7EE68FD8
    private const string Suffix = "1E4C9B93F3F0682250B6CF8331B7EE68FD8";

    private sealed class Handler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        public Uri? LastUri { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            LastUri = request.RequestUri;
            return Task.FromResult(respond(request));
        }
    }

    private static HibpBreachedPasswordChecker Checker(Handler handler) =>
        new(new HttpClient(handler) { BaseAddress = new Uri(HibpBreachedPasswordChecker.Host) });

    private static HttpResponseMessage Text(string body) => new(HttpStatusCode.OK) { Content = new StringContent(body) };

    [Fact]
    public async Task Hibp_checker_sends_only_a_five_character_prefix_and_finds_the_suffix()
    {
        var handler = new Handler(_ => Text($"0018A45C4D1DEF81644B54AB7F969B88D65:0\r\n{Suffix}:9545824\r\nFFFFF00000000000000000000000000000A:2"));

        var result = await Checker(handler).IsBreachedAsync("password", CancellationToken.None);

        Assert.True(result);
        Assert.Equal("/range/5BAA6", handler.LastUri!.AbsolutePath);
        Assert.Equal(string.Empty, handler.LastUri.Query);
        Assert.DoesNotContain("password", handler.LastUri.AbsolutePath, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Padding_rows_with_count_zero_do_not_count_as_a_hit()
    {
        var handler = new Handler(_ => Text($"{Suffix}:0\r\n"));

        Assert.False(await Checker(handler).IsBreachedAsync("password", CancellationToken.None));
    }

    [Fact]
    public async Task Hibp_checker_answers_unknown_when_the_service_fails()
    {
        Assert.Null(await Checker(new Handler(_ => new HttpResponseMessage(HttpStatusCode.ServiceUnavailable))).IsBreachedAsync("x", CancellationToken.None));
        Assert.Null(await Checker(new Handler(_ => throw new HttpRequestException("down"))).IsBreachedAsync("x", CancellationToken.None));
    }

    [Fact]
    public async Task Validator_rejects_breached_and_accepts_when_lookup_is_unknown()
    {
        var validator = new BreachedPasswordValidator(new BreachedChecker(), NullLogger<BreachedPasswordValidator>.Instance);
        var user = new AppUser();

        var bad = await validator.ValidateAsync(null!, user, BreachedChecker.Leaked);
        var unknown = await validator.ValidateAsync(null!, user, "unknown-lookup-password");

        Assert.Contains(bad.Errors, e => e.Code == "PasswordBreached");
        Assert.True(unknown.Succeeded);
    }

    [GeneratedRegex(@"confirm-email\?userId=(?<id>[0-9a-f-]{36})&token=(?<token>[A-Za-z0-9_-]+)")]
    private static partial Regex ConfirmLink();

    [Fact]
    public async Task Choosing_a_breached_password_at_confirmation_is_refused()
    {
        var client = api.Factory.CreateClient();
        var email = $"user-{Guid.NewGuid():N}@example.test";
        await client.PostAsJsonAsync("/api/v1/auth/register", new { email, displayName = "Ada", dateOfBirth = "1990-01-01", ageConfirmed = true, termsAccepted = true });
        var link = ConfirmLink().Match(Assert.Single(api.Mail.SentTo(email)).TextBody);

        var response = await client.PostAsJsonAsync("/api/v1/auth/confirm-email",
            new { userId = link.Groups["id"].Value, token = link.Groups["token"].Value, password = BreachedChecker.Leaked });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("data breach", await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }
}
