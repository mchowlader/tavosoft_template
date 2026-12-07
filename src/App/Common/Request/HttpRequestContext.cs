using System.Net;
using System.Security.Claims;

namespace TavoSoft.App.Common.Request;

public sealed class HttpRequestContext(IHttpContextAccessor httpContextAccessor) : IRequestContext
{
    public IPAddress? ClientIp => httpContextAccessor.HttpContext?.Connection.RemoteIpAddress;

    public string? UserAgent
    {
        get
        {
            string? ua = httpContextAccessor.HttpContext?.Request.Headers.UserAgent.ToString();
            if (string.IsNullOrWhiteSpace(ua))
            {
                return null;
            }

            return ua.Length <= 512 ? ua : ua[..512];
        }
    }

    public string RequestId => httpContextAccessor.HttpContext?.TraceIdentifier ?? string.Empty;

    public Guid? UserId
    {
        get
        {
            string? raw = httpContextAccessor.HttpContext?.User.FindFirstValue(ClaimTypes.NameIdentifier);
            return Guid.TryParse(raw, out Guid id) ? id : null;
        }
    }

    public string Path => httpContextAccessor.HttpContext?.Request.Path.Value ?? string.Empty;

    public string Method => httpContextAccessor.HttpContext?.Request.Method ?? string.Empty;
}
