using System.Net;
using System.Net.Http.Json;
using Scentia.Api.Tests.Support;

namespace Scentia.Api.Tests;

public sealed class RateLimitTests(RateLimitedApiFixture api) : IClassFixture<RateLimitedApiFixture>
{
    [Fact]
    public async Task Auth_endpoints_are_rate_limited_per_client()
    {
        var client = api.Factory.CreateClient();
        var statuses = new List<HttpStatusCode>();

        for (var i = 0; i < 6; i++)
        {
            var response = await client.PostAsJsonAsync("/api/v1/auth/confirm-email",
                new { userId = Guid.NewGuid(), token = "AAAA" });
            statuses.Add(response.StatusCode);
        }

        Assert.Contains(HttpStatusCode.TooManyRequests, statuses);
        Assert.Equal(HttpStatusCode.BadRequest, statuses[0]);
    }
}
