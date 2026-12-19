using System.Net;

namespace TavoSoft.App.Data.Entities;

public enum ThirdPartyApiDirection
{
    Outbound = 0,
    Inbound = 1
}

/// <summary>
/// Append-only audit record for outbound 3rd-party API calls (SMS, payment, courier)
/// and inbound external webhook/partner API requests stored in PostgreSQL third_party_api_logs.
/// </summary>
public sealed class ThirdPartyApiLog
{
    public Guid Id { get; set; }
    public DateTimeOffset OccurredAtUtc { get; set; }
    public ThirdPartyApiDirection Direction { get; set; }
    public string ApiName { get; set; } = string.Empty;
    public string Operation { get; set; } = string.Empty;
    public string HttpMethod { get; set; } = string.Empty;
    public string Endpoint { get; set; } = string.Empty;
    public string? RequestHeaders { get; set; }
    public string? RequestPayload { get; set; }
    public int? ResponseStatusCode { get; set; }
    public string? ResponseHeaders { get; set; }
    public string? ResponsePayload { get; set; }
    public bool IsSuccess { get; set; }
    public string? TargetIdentifier { get; set; }
    public string? ExternalReferenceId { get; set; }
    public string? ErrorCode { get; set; }
    public string? ErrorMessage { get; set; }
    public int DurationMs { get; set; }
    public string CorrelationId { get; set; } = string.Empty;
    public Guid? ActorUserId { get; set; }
    public IPAddress? ClientIp { get; set; }
}
