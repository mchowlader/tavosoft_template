using System.Net;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.Options;
using TavoSoft.App.Common.Options;

namespace TavoSoft.App.Common.Security;

public static class ForwardedHeadersExtensions
{
    public static IServiceCollection AddAppForwardedHeaders(this IServiceCollection services)
    {
        // Configure lazily from IOptions<ProxyOptions> so deferred configuration providers are always honored.
        services.AddOptions<ForwardedHeadersOptions>()
            .Configure<IOptions<ProxyOptions>>((options, proxyOpts) =>
            {
                ProxyOptions proxyOptions = proxyOpts.Value;
                options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
                options.ForwardLimit = proxyOptions.ForwardLimit;

                // Security rule: NEVER clear KnownProxies or KnownIPNetworks.
                foreach (string proxy in proxyOptions.KnownProxies)
                {
                    if (!string.IsNullOrWhiteSpace(proxy))
                    {
                        options.KnownProxies.Add(IPAddress.Parse(proxy.Trim()));
                    }
                }

                foreach (string network in proxyOptions.KnownNetworks)
                {
                    if (!string.IsNullOrWhiteSpace(network))
                    {
                        options.KnownIPNetworks.Add(System.Net.IPNetwork.Parse(network.Trim()));
                    }
                }
            });

        return services;
    }
}
