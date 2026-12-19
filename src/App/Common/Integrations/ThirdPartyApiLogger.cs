using System.Net;
using System.Security.Claims;
using TavoSoft.App.Common.Time;
using TavoSoft.App.Data;
using TavoSoft.App.Data.Entities;

namespace TavoSoft.App.Common.Integrations;

public sealed record ThirdPartyApiLogEntry(
    ThirdPartyApiDirection Direction,
    string ApiName,
    string Operation,
    string HttpMethod,
    string Endpoint,
    string? RequestHeaders,
    string? RequestPayload,
    int? ResponseStatusCode,
    string? ResponseHeaders,
    string? ResponsePayload,
    bool IsSuccess,
    string? RequestContentType = null,
    string? ResponseContentType = null,
    string? TargetIdentifier = null,
    string? ExternalReferenceId = null,
    string? ErrorCode = null,
    string? ErrorMessage = null,
    int DurationMs = 0,
    string? CorrelationId = null,
    Guid? ActorUserId = null,
    IPAddress? ClientIp = null);

/// <summary>
/// Persists sanitized outbound/inbound 3rd-party API request and response logs in an isolated DI scope
/// so outer business transaction rollbacks never erase incident evidence.
/// </summary>
public interface IThirdPartyApiLogger
{
    Task<Guid> LogAsync(ThirdPartyApiLogEntry entry, CancellationToken cancellationToken = default);
}

public sealed partial class ThirdPartyApiLogger(
    IServiceScopeFactory scopeFactory,
    IHttpContextAccessor httpContextAccessor,
    IClock clock,
    ILogger<ThirdPartyApiLogger> logger) : IThirdPartyApiLogger
{
    [LoggerMessage(
        EventId = 5200,
        Level = LogLevel.Error,
        Message = "Failed to persist ThirdPartyApiLog for {ApiName}.{Operation} (CorrelationId: {CorrelationId}).")]
    private static partial void LogPersistenceFailure(
        ILogger logger,
        Exception exception,
        string apiName,
        string operation,
        string correlationId);

    public async Task<Guid> LogAsync(ThirdPartyApiLogEntry entry, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(entry);

        HttpContext? httpContext = httpContextAccessor.HttpContext;
        string correlationId = !string.IsNullOrWhiteSpace(entry.CorrelationId)
            ? entry.CorrelationId
            : (!string.IsNullOrWhiteSpace(httpContext?.TraceIdentifier)
                ? httpContext.TraceIdentifier
                : "background");

        Guid? actorUserId = entry.ActorUserId ?? ResolveAmbientUserId(httpContext);
        IPAddress? clientIp = entry.ClientIp ?? httpContext?.Connection.RemoteIpAddress;

        Guid logId = Guid.CreateVersion7();
        string safeApiName = string.IsNullOrWhiteSpace(entry.ApiName)
            ? "Unknown"
            : ThirdPartyPayloadSanitizer.TruncateExact(entry.ApiName.Trim(), 100);
        string safeOperation = string.IsNullOrWhiteSpace(entry.Operation)
            ? "Execute"
            : ThirdPartyPayloadSanitizer.TruncateExact(entry.Operation.Trim(), 100);

        ThirdPartyApiLog entity = new()
        {
            Id = logId,
            OccurredAtUtc = clock.UtcNow,
            Direction = entry.Direction,
            ApiName = safeApiName,
            Operation = safeOperation,
            HttpMethod = string.IsNullOrWhiteSpace(entry.HttpMethod)
                ? "HTTP"
                : ThirdPartyPayloadSanitizer.TruncateExact(entry.HttpMethod.Trim().ToUpperInvariant(), 16),
            Endpoint = ThirdPartyPayloadSanitizer.SanitizeEndpoint(entry.Endpoint, 512),
            RequestHeaders = ThirdPartyPayloadSanitizer.SanitizeRawHeadersText(entry.RequestHeaders),
            RequestPayload = ThirdPartyPayloadSanitizer.SanitizePayload(entry.RequestPayload, entry.RequestContentType),
            ResponseStatusCode = entry.ResponseStatusCode,
            ResponseHeaders = ThirdPartyPayloadSanitizer.SanitizeRawHeadersText(entry.ResponseHeaders),
            ResponsePayload = ThirdPartyPayloadSanitizer.SanitizePayload(entry.ResponsePayload, entry.ResponseContentType),
            IsSuccess = entry.IsSuccess,
            TargetIdentifier = string.IsNullOrWhiteSpace(entry.TargetIdentifier)
                ? null
                : ThirdPartyPayloadSanitizer.TruncateExact(entry.TargetIdentifier.Trim(), 128),
            ExternalReferenceId = string.IsNullOrWhiteSpace(entry.ExternalReferenceId)
                ? null
                : ThirdPartyPayloadSanitizer.TruncateExact(entry.ExternalReferenceId.Trim(), 128),
            ErrorCode = string.IsNullOrWhiteSpace(entry.ErrorCode)
                ? null
                : ThirdPartyPayloadSanitizer.TruncateExact(entry.ErrorCode.Trim(), 64),
            ErrorMessage = string.IsNullOrWhiteSpace(entry.ErrorMessage)
                ? null
                : ThirdPartyPayloadSanitizer.TruncateExact(entry.ErrorMessage.Trim(), 1000),
            DurationMs = Math.Max(0, entry.DurationMs),
            CorrelationId = ThirdPartyPayloadSanitizer.TruncateExact(correlationId.Trim(), 128),
            ActorUserId = actorUserId,
            ClientIp = clientIp
        };

        try
        {
            using CancellationTokenSource timeoutCts = new(TimeSpan.FromSeconds(5));
            await using AsyncServiceScope scope = scopeFactory.CreateAsyncScope();
            AppDbContext db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.ThirdPartyApiLogs.Add(entity);
            await db.SaveChangesAsync(timeoutCts.Token);
        }
        catch (Exception ex)
        {
            LogPersistenceFailure(logger, ex, safeApiName, safeOperation, correlationId);
        }

        return logId;
    }

    private static Guid? ResolveAmbientUserId(HttpContext? httpContext)
    {
        string? raw = httpContext?.User.FindFirstValue(ClaimTypes.NameIdentifier);
        return Guid.TryParse(raw, out Guid id) ? id : null;
    }
}
