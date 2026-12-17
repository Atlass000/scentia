using Microsoft.Extensions.Configuration;
using System.Net;
using System.Net.Http.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Scentia.Api.Tests.Support;

namespace Scentia.Api.Tests;

/// <summary>M5 sweeps that walk every endpoint, so a new route cannot quietly skip a protection.</summary>
public sealed partial class HardeningTests(ApiFixture api) : IClassFixture<ApiFixture>
{
    [GeneratedRegex(@"\{[^}]+\}")]
    private static partial Regex RouteParameter();

    private IEnumerable<(string Method, string Path, RouteEndpoint Endpoint)> Routes() =>
        api.Factory.Services.GetServices<EndpointDataSource>().SelectMany(s => s.Endpoints).OfType<RouteEndpoint>()
            .Where(e => e.RoutePattern.RawText?.StartsWith("/api/", StringComparison.Ordinal) == true)
            .SelectMany(e => (e.Metadata.GetMetadata<IHttpMethodMetadata>()?.HttpMethods ?? ["GET"])
                .Select(m => (m, RouteParameter().Replace(e.RoutePattern.RawText!, Guid.NewGuid().ToString()), e)));

    private static Task<HttpResponseMessage> Call(HttpClient client, string method, string path) =>
        client.SendAsync(new HttpRequestMessage(new HttpMethod(method), path)
        {
            Content = method is "GET" or "DELETE" or "HEAD" ? null : JsonContent.Create(new { }),
        });

    [Fact]
    public async Task Without_signing_in_every_endpoint_that_is_not_public_answers_401()
    {
        var anonymous = TestUsers.NewClient(api);
        var open = new List<string>();
        foreach (var (method, path, endpoint) in Routes().Where(r => r.Endpoint.Metadata.GetMetadata<IAllowAnonymous>() is null))
        {
            var response = await Call(anonymous, method, path);
            if (response.StatusCode != HttpStatusCode.Unauthorized)
            {
                open.Add($"{method} {endpoint.RoutePattern.RawText} -> {(int)response.StatusCode}");
            }
        }

        Assert.Empty(open);
    }

    [Fact]
    public async Task An_ordinary_signed_in_user_is_refused_by_every_admin_endpoint()
    {
        var user = await TestUsers.SignedInAsync(api);
        var admin = Routes().Where(r => r.Path.StartsWith("/api/v1/admin", StringComparison.Ordinal)).ToList();
        Assert.NotEmpty(admin);

        var allowed = new List<string>();
        foreach (var (method, path, endpoint) in admin)
        {
            var response = await Call(user.Client, method, path);
            if (response.StatusCode != HttpStatusCode.Forbidden)
            {
                allowed.Add($"{method} {endpoint.RoutePattern.RawText} -> {(int)response.StatusCode}");
            }
        }

        Assert.Empty(allowed);
    }

    [Fact]
    public async Task Every_response_carries_the_security_headers_and_no_cors_permission()
    {
        var client = TestUsers.NewClient(api);
        foreach (var path in new[] { "/health", "/api/v1/notes", "/api/v1/me", "/no-such-page" })
        {
            var response = await client.GetAsync(path);
            var h = response.Headers;
            Assert.Equal("nosniff", h.GetValues("X-Content-Type-Options").Single());
            Assert.Equal("DENY", h.GetValues("X-Frame-Options").Single());
            Assert.Equal("no-referrer", h.GetValues("Referrer-Policy").Single());
            Assert.Contains("frame-ancestors 'none'", h.GetValues("Content-Security-Policy").Single());
            // Only the public note vocabulary may be cached; everything else (accounts, errors) must not be.
            if (path != "/api/v1/notes") Assert.Contains("no-store", h.GetValues("Cache-Control").Single());
            Assert.Contains("camera=()", h.GetValues("Permissions-Policy").Single());
            Assert.Equal("same-origin", h.GetValues("Cross-Origin-Opener-Policy").Single());
            Assert.Equal("same-origin", h.GetValues("Cross-Origin-Resource-Policy").Single());
            Assert.False(h.Contains("Access-Control-Allow-Origin"), path);
            Assert.False(h.Contains("Server"), path);
            Assert.False(h.Contains("X-Powered-By"), path);
        }
    }

    [Theory]
    [InlineData("/.env")]
    [InlineData("/.git/config")]
    [InlineData("/appsettings.json")]
    [InlineData("/appsettings.Production.json")]
    [InlineData("/Scentia.Api.dll")]
    [InlineData("/swagger/index.html")]
    [InlineData("/openapi/v1.json")]
    [InlineData("/api/v1/../appsettings.json")]
    [InlineData("/Dockerfile")]
    [InlineData("/web.config")]
    public async Task Files_and_tools_that_must_stay_private_are_not_served(string path)
    {
        var response = await TestUsers.NewClient(api).GetAsync(path);

        Assert.True(response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Unauthorized or HttpStatusCode.BadRequest, $"{path} -> {(int)response.StatusCode}");
        var body = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain("ConnectionStrings", body);
        Assert.DoesNotContain("SecretKey", body);
    }

    [Fact]
    public async Task Hostile_text_in_a_name_is_stored_as_text_and_only_ever_served_as_json()
    {
        var email = $"xss-{Guid.NewGuid():N}@example.test";
        var client = TestUsers.NewClient(api);
        const string payload = "<script>alert(1)</script><img src=x onerror=alert(2)>";

        var response = await client.PostAsJsonAsync("/api/v1/auth/register",
            new { email, displayName = payload, dateOfBirth = "1990-01-01", ageConfirmed = true, termsAccepted = true });

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        Assert.StartsWith("application/", response.Content.Headers.ContentType?.MediaType);
        // The API answers JSON only, so nothing here is ever interpreted as HTML.
        Assert.DoesNotContain("<html", await response.Content.ReadAsStringAsync(), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Overlong_and_malformed_input_is_refused_not_stored()
    {
        var client = TestUsers.NewClient(api);
        var tooLong = new string('a', 300);
        var cases = new object[]
        {
            new { email = tooLong + "@example.test", displayName = "Ada", dateOfBirth = "1990-01-01", ageConfirmed = true, termsAccepted = true },
            new { email = $"a-{Guid.NewGuid():N}@example.test", displayName = tooLong, dateOfBirth = "1990-01-01", ageConfirmed = true, termsAccepted = true },
            new { email = "not-an-email", displayName = "Ada", dateOfBirth = "1990-01-01", ageConfirmed = true, termsAccepted = true },
            new { email = "a b@example.test", displayName = "Ada", dateOfBirth = "1990-01-01", ageConfirmed = true, termsAccepted = true },
        };

        foreach (var body in cases)
        {
            Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/v1/auth/register", body)).StatusCode);
        }
    }
}

public sealed class DisposableEmailTests(ApiFixture api) : IClassFixture<ApiFixture>
{
    [Theory]
    [InlineData("a@mailinator.com", true)]
    [InlineData("a@MAILINATOR.COM", true)]
    [InlineData("a@sub.yopmail.com", true)]
    [InlineData("a@gmail.com", false)]
    [InlineData("a@outlook.com", false)]
    [InlineData("a@notmailinator.com", false)]
    [InlineData("no-at-sign", false)]
    public void Known_throwaway_providers_are_blocked_and_real_ones_are_not(string email, bool blocked)
    {
        Assert.Equal(blocked, Scentia.Identity.Application.DisposableEmail.IsBlocked(email));
    }

    [Fact]
    public void The_owner_can_add_domains_through_configuration()
    {
        Assert.True(Scentia.Identity.Application.DisposableEmail.IsBlocked("x@bad.example", ["bad.example"]));
    }

    [Fact]
    public async Task Sign_up_with_a_throwaway_address_is_refused_with_a_clear_message()
    {
        var client = Support.TestUsers.NewClient(api);
        var response = await client.PostAsJsonAsync("/api/v1/auth/register",
            new { email = $"x{Guid.NewGuid():N}@mailinator.com", displayName = "Ada", dateOfBirth = "1990-01-01", ageConfirmed = true, termsAccepted = true });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("permanent e-mail", await response.Content.ReadAsStringAsync());
    }
}

public sealed class ProductionSettingsTests
{
    private static Microsoft.Extensions.Configuration.IConfiguration Config(params (string Key, string? Value)[] values) =>
        new Microsoft.Extensions.Configuration.ConfigurationBuilder()
            .AddInMemoryCollection(values.Select(v => new KeyValuePair<string, string?>(v.Key, v.Value))).Build();

    private static readonly (string, string?)[] Good =
    [
        ("Web:BaseUrl", "https://scentia.example"), ("AllowedHosts", "scentia.example"),
        ("ConnectionStrings:Default", "Host=db;Database=s;Username=u;Password=p;SSL Mode=Require"),
        ("Mail:Host", "smtp.example.com"), ("Mail:UseTls", "true"),
        ("DataProtection:CertificatePath", "/run/secrets/dp.pfx"),
        ("Security:HumanCheck:SecretKey", "turnstile-secret-example"),
    ];

    [Fact]
    public void A_safe_production_configuration_has_no_problems()
    {
        Assert.Empty(Scentia.Api.ProductionSettingsCheck.Problems(Config(Good)));
    }

    [Fact]
    public void The_migrate_only_deployment_step_may_migrate()
    {
        var settings = Good.Append(("Database:MigrateOnStartup", "true")).Append(("Database:MigrateOnly", "true")).ToArray();

        Assert.Empty(Scentia.Api.ProductionSettingsCheck.Problems(Config(settings)));
    }

    [Theory]
    [InlineData("Web:BaseUrl", "http://scentia.example")]
    [InlineData("AllowedHosts", "*")]
    [InlineData("ConnectionStrings:Default", "Host=db;Database=s;Username=u;Password=p")]
    [InlineData("Mail:Host", "localhost")]
    [InlineData("Mail:UseTls", "false")]
    [InlineData("Database:MigrateOnStartup", "true")]
    [InlineData("DataProtection:CertificatePath", "")]
    [InlineData("Security:HumanCheck:SecretKey", "")]
    [InlineData("Security:HumanCheck:Enabled", "false")]
    public void Each_unsafe_setting_is_reported(string key, string value)
    {
        var settings = Good.Where(g => g.Item1 != key).Append((key, value)).ToArray();

        Assert.Single(Scentia.Api.ProductionSettingsCheck.Problems(Config(settings)));
    }
}
