using System.Net;

namespace TavoSoft.App.Data.Entities;

/// <summary>
/// Append-only unhandled 5xx application error log stored in PostgreSQL error_logs.
/// </summary>
public sealed class ErrorLog
{
    public Guid Id { get; set; }
    public DateTimeOffset OccurredAtUtc { get; set; }
    public string RequestId { get; set; } = string.Empty;
    public string HttpMethod { get; set; } = string.Empty;
    public string RequestPath { get; set; } = string.Empty;
    public string? QueryString { get; set; }
    public Guid? UserId { get; set; }
    public IPAddress? ClientIp { get; set; }
    public string ExceptionType { get; set; } = string.Empty;
    public string Message { get; set; } = string.Empty;
    public string? StackTrace { get; set; }
    public int StatusCode { get; set; }
}
