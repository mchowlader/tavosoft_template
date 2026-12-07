using System.Text.Json;
using TavoSoft.App.Common.Request;
using TavoSoft.App.Common.Time;
using TavoSoft.App.Data;
using TavoSoft.App.Data.Entities;

namespace TavoSoft.App.Features.Audit;

public interface IAuditWriter
{
    Task WriteAsync(
        string action,
        string entityType,
        string entityId,
        string summary,
        Guid? overrideActorUserId = null,
        string? actorType = null,
        object? metadata = null,
        CancellationToken cancellationToken = default);
}

public sealed class AuditWriter(
    AppDbContext dbContext,
    IRequestContext requestContext,
    IClock clock) : IAuditWriter
{
    public async Task WriteAsync(
        string action,
        string entityType,
        string entityId,
        string summary,
        Guid? overrideActorUserId = null,
        string? actorType = null,
        object? metadata = null,
        CancellationToken cancellationToken = default)
    {
        Guid? effectiveActorId = overrideActorUserId ?? requestContext.UserId;
        string effectiveActorType = !string.IsNullOrWhiteSpace(actorType)
            ? actorType
            : effectiveActorId.HasValue ? "User" : "Anonymous";

        AuditLog log = new()
        {
            Id = Guid.CreateVersion7(),
            OccurredAtUtc = clock.UtcNow,
            ActorUserId = effectiveActorId,
            ActorType = Truncate(effectiveActorType, 20),
            Action = Truncate(action, 100),
            EntityType = Truncate(entityType, 100),
            EntityId = Truncate(entityId, 100),
            ClientIp = requestContext.ClientIp,
            UserAgent = requestContext.UserAgent,
            RequestId = Truncate(requestContext.RequestId, 128),
            Summary = Truncate(summary, 500),
            MetadataJson = metadata is null ? null : JsonSerializer.Serialize(metadata)
        };

        dbContext.AuditLogs.Add(log);
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    private static string Truncate(string value, int maxLength)
    {
        if (string.IsNullOrEmpty(value))
        {
            return string.Empty;
        }

        return value.Length <= maxLength ? value : value[..maxLength];
    }
}
