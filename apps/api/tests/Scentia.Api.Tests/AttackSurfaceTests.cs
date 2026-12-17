using System.Net;
using System.Net.Http.Json;
using System.Text;
using Microsoft.AspNetCore.Mvc.Testing;
using Scentia.Api.Tests.Support;
using Scentia.Billing.Infrastructure;

namespace Scentia.Api.Tests;

/// <summary>Attack-style tests for the OWASP-style checklist in docs/security-gates/vulnerability-checklist.md.</summary>
public sealed class AttackSurfaceTests(ApiFixture api) : IClassFixture<ApiFixture>
{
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

    [Theory]
    [InlineData("https://checkout.stripe.com/c/pay/abc", true)]
    [InlineData("https://billing.stripe.com/p/session/abc", true)]
    [InlineData("http://checkout.stripe.com/c/pay/abc", false)]
    [InlineData("https://evil.example/c/pay", false)]
    [InlineData("https://checkout.stripe.com.evil.example/", false)]
    [InlineData("https://notstripe.com/", false)]
    [InlineData("https://user:pw@checkout.stripe.com/", false)]
    public void Only_https_stripe_hosts_are_accepted_as_redirect_targets(string url, bool expected) =>
        Assert.Equal(expected, StripeHttpGateway.IsStripeHttpsUrl(new Uri(url)));

    [Fact]
    public async Task Register_ignores_extra_privileged_fields_and_never_signs_in()
    {
        var client = NewClient();
        var email = $"mass-{Guid.NewGuid():N}@example.test";

        var response = await client.PostAsJsonAsync("/api/v1/auth/register", new
        {
            email, displayName = "Mallory", dateOfBirth = "1990-01-01", ageConfirmed = true, termsAccepted = true,
            role = "Admin", isAdmin = true, emailConfirmed = true, plan = "premium", id = Guid.NewGuid(), lockoutEnd = (string?)null,
        });

        Assert.True(response.IsSuccessStatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/v1/me")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/v1/admin/dashboard")).StatusCode);
    }

    [Theory]
    [InlineData("' OR '1'='1")]
    [InlineData("'; DROP TABLE catalog.fragrances; --")]
    [InlineData("\" OR 1=1 --")]
    [InlineData("%' UNION SELECT NULL--")]
    public async Task Sql_injection_payloads_in_search_are_harmless(string payload)
    {
        var client = NewClient();

        var response = await client.GetAsync($"/api/v1/fragrances/search?notes={Uri.EscapeDataString(payload)}&avoid={Uri.EscapeDataString(payload)}&preference={Uri.EscapeDataString(payload)}");

        Assert.True((int)response.StatusCode < 500, $"status {(int)response.StatusCode}");
        Assert.True((await client.GetAsync("/api/v1/fragrances/notes")).StatusCode != HttpStatusCode.InternalServerError);
    }

    [Theory]
    [InlineData("/api/v1/auth/login")]
    [InlineData("/api/v1/auth/register")]
    public async Task Multipart_and_form_bodies_are_rejected_on_json_endpoints(string path)
    {
        var client = NewClient();
        using var multipart = new MultipartFormDataContent { { new ByteArrayContent(Encoding.UTF8.GetBytes("<?php system($_GET[0]); ?>")), "file", "shell.php" } };

        var upload = await client.PostAsync(path, multipart);
        var form = await client.PostAsync(path, new FormUrlEncodedContent(new Dictionary<string, string> { ["email"] = "a@b.test", ["password"] = "x" }));

        Assert.InRange((int)upload.StatusCode, 400, 499);
        Assert.InRange((int)form.StatusCode, 400, 499);
    }

    [Fact]
    public async Task Cross_site_form_post_with_foreign_origin_is_rejected()
    {
        var client = api.Factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/logout");
        request.Headers.Add("Origin", "https://evil.example");

        var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }
}
