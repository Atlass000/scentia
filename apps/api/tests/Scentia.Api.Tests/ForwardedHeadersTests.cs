using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;

namespace Scentia.Api.Tests;

public sealed class ForwardedHeadersTests
{
    private static async Task<string> AddressSeenAsync(string connectionFrom, Dictionary<string, string?> config, string forwardedFor)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(config).Build();
        using var host = await new HostBuilder().ConfigureWebHost(web => web
            .UseTestServer()
            .Configure(app =>
            {
                app.Use((context, next) =>
                {
                    context.Connection.RemoteIpAddress = IPAddress.Parse(connectionFrom);
                    return next();
                });
                if (ForwardedHeadersSetup.Build(configuration) is { } options)
                {
                    app.UseForwardedHeaders(options);
                }

                app.Run(context => context.Response.WriteAsync(context.Connection.RemoteIpAddress?.ToString() ?? "none"));
            })).StartAsync();

        var client = host.GetTestClient();
        var request = new HttpRequestMessage(HttpMethod.Get, "/");
        request.Headers.Add("X-Forwarded-For", forwardedFor);
        return await (await client.SendAsync(request)).Content.ReadAsStringAsync();
    }

    [Fact]
    public async Task Without_proxy_settings_the_header_is_ignored()
    {
        Assert.Equal("203.0.113.9", await AddressSeenAsync("203.0.113.9", [], "1.2.3.4"));
    }

    [Fact]
    public async Task Header_from_a_known_proxy_is_used()
    {
        var config = new Dictionary<string, string?> { ["Proxy:KnownNetworks:0"] = "172.16.0.0/12" };
        Assert.Equal("198.51.100.7", await AddressSeenAsync("172.18.0.2", config, "198.51.100.7"));
    }

    [Fact]
    public async Task Header_from_an_unknown_sender_is_ignored()
    {
        var config = new Dictionary<string, string?> { ["Proxy:KnownProxies:0"] = "10.0.0.5" };
        Assert.Equal("203.0.113.9", await AddressSeenAsync("203.0.113.9", config, "1.2.3.4"));
    }

    [Fact]
    public async Task Only_the_address_the_proxy_saw_is_taken_when_a_client_prepends_its_own()
    {
        var config = new Dictionary<string, string?> { ["Proxy:KnownProxies:0"] = "10.0.0.5" };
        Assert.Equal("198.51.100.7", await AddressSeenAsync("10.0.0.5", config, "6.6.6.6, 198.51.100.7"));
    }

    [Fact]
    public void A_malformed_network_entry_stops_startup()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Proxy:KnownNetworks:0"] = "nonsense" }).Build();
        Assert.Throws<InvalidOperationException>(() => ForwardedHeadersSetup.Build(configuration));
    }
}
