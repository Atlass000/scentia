using System.Net;
using Microsoft.AspNetCore.HttpOverrides;

namespace Scentia.Api;

/// <summary>
/// Behind a reverse proxy every connection comes from the proxy, so per-address limits and the anonymous
/// search quota would all share one "client". <c>X-Forwarded-For</c> is only believed when the connection comes
/// from a proxy listed in <c>Proxy:KnownProxies</c> (addresses) or <c>Proxy:KnownNetworks</c> (CIDR, for example
/// the docker network). With neither set the headers are ignored, so a client cannot fake its address (ASVS V13).
/// </summary>
public static class ForwardedHeadersSetup
{
    public static ForwardedHeadersOptions? Build(IConfiguration configuration)
    {
        var proxies = configuration.GetSection("Proxy:KnownProxies").GetChildren()
            .Select(c => c.Value).Where(v => !string.IsNullOrWhiteSpace(v)).Select(v => v!.Trim()).ToList();
        var networks = configuration.GetSection("Proxy:KnownNetworks").GetChildren()
            .Select(c => c.Value).Where(v => !string.IsNullOrWhiteSpace(v)).Select(v => v!.Trim()).ToList();

        if (proxies.Count == 0 && networks.Count == 0)
        {
            return null;
        }

        var options = new ForwardedHeadersOptions
        {
            ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto,
            // One proxy in front of us: take the address that proxy saw, never anything a client prepended.
            ForwardLimit = 1,
            RequireHeaderSymmetry = false,
        };
        options.KnownProxies.Clear();
        options.KnownIPNetworks.Clear();
        foreach (var proxy in proxies)
        {
            options.KnownProxies.Add(IPAddress.Parse(proxy));
        }

        foreach (var network in networks)
        {
            var parts = network.Split('/', 2);
            if (parts.Length != 2 || !IPAddress.TryParse(parts[0], out var prefix) || !int.TryParse(parts[1], out var length))
            {
                throw new InvalidOperationException($"Proxy:KnownNetworks entry '{network}' is not in the form 10.0.0.0/8.");
            }

            options.KnownIPNetworks.Add(new System.Net.IPNetwork(prefix, length));
        }

        return options;
    }
}
