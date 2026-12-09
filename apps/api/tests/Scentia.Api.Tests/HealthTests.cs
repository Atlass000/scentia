using System.Net;
using Scentia.Api.Tests.Support;

namespace Scentia.Api.Tests;

public sealed class HealthTests(ApiFixture api) : IClassFixture<ApiFixture>
{
    private readonly HttpClient _client = api.Factory.CreateClient();

    [Fact]
    public async Task Health_returns_ok()
    {
        var response = await _client.GetAsync("/health");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Theory]
    [InlineData("X-Content-Type-Options", "nosniff")]
    [InlineData("X-Frame-Options", "DENY")]
    [InlineData("Referrer-Policy", "no-referrer")]
    public async Task Responses_carry_security_headers(string name, string expected)
    {
        var response = await _client.GetAsync("/health");

        Assert.True(response.Headers.TryGetValues(name, out var values));
        Assert.Equal(expected, Assert.Single(values));
    }

    [Fact]
    public async Task Unknown_route_is_denied_by_default_without_a_stack_trace()
    {
        var response = await _client.GetAsync("/does-not-exist");

        // Deny by default: anonymous callers cannot tell real protected routes from missing ones.
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain("   at ", body, StringComparison.Ordinal);
    }
}
