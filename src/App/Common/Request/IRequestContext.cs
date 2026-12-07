using System.Net;

namespace TavoSoft.App.Common.Request;

/// <summary>
/// Per-request ambient context resolved safely from ASP.NET Core (never raw spoofable headers).
/// </summary>
public interface IRequestContext
{
    IPAddress? ClientIp { get; }
    string? UserAgent { get; }
    string RequestId { get; }
    Guid? UserId { get; }
    string Path { get; }
    string Method { get; }
}
