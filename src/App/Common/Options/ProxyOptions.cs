using System.Collections.ObjectModel;
using System.ComponentModel.DataAnnotations;
using System.Net;

namespace TavoSoft.App.Common.Options;

public sealed class ProxyOptions : IValidatableObject
{
    public const string SectionName = "Proxy";

    public Collection<string> KnownProxies { get; } = [];

    public Collection<string> KnownNetworks { get; } = [];

    [Range(1, 10)]
    public int ForwardLimit { get; init; } = 1;

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        foreach (string rawProxy in KnownProxies)
        {
            if (string.IsNullOrWhiteSpace(rawProxy) || !IPAddress.TryParse(rawProxy.Trim(), out _))
            {
                yield return new ValidationResult(
                    $"Invalid IP address '{rawProxy}' in Proxy:KnownProxies.",
                    [nameof(KnownProxies)]);
            }
        }

        foreach (string rawNetwork in KnownNetworks)
        {
            if (string.IsNullOrWhiteSpace(rawNetwork)
                || !System.Net.IPNetwork.TryParse(rawNetwork.Trim(), out System.Net.IPNetwork parsed))
            {
                yield return new ValidationResult(
                    $"Invalid CIDR network '{rawNetwork}' in Proxy:KnownNetworks.",
                    [nameof(KnownNetworks)]);
                continue;
            }

            if (parsed.PrefixLength == 0)
            {
                yield return new ValidationResult(
                    $"Wildcard network '{rawNetwork}' (/0) is forbidden in Proxy:KnownNetworks.",
                    [nameof(KnownNetworks)]);
            }
        }
    }
}
