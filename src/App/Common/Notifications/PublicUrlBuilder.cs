using Microsoft.Extensions.Options;
using TavoSoft.App.Common.Options;

namespace TavoSoft.App.Common.Notifications;

/// <summary>
/// Builds absolute public links (invite, password reset) for emails without exposing HttpContext to Handlers.
/// </summary>
public interface IPublicUrlBuilder
{
    string Build(string relativePathAndQuery);
}

public sealed class PublicUrlBuilder(
    IOptions<EmailOptions> options,
    IHttpContextAccessor httpContextAccessor,
    IHostEnvironment environment) : IPublicUrlBuilder
{
    public string Build(string relativePathAndQuery)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(relativePathAndQuery);

        string baseUrl = options.Value.PublicBaseUrl.Trim().TrimEnd('/');

        // Only Development may derive the origin from the incoming request; elsewhere Host headers are not trusted for links.
        if (baseUrl.Length == 0 && environment.IsDevelopment())
        {
            HttpRequest? request = httpContextAccessor.HttpContext?.Request;
            if (request is not null)
            {
                baseUrl = $"{request.Scheme}://{request.Host}";
            }
        }

        return baseUrl.Length == 0 ? relativePathAndQuery : baseUrl + relativePathAndQuery;
    }
}
