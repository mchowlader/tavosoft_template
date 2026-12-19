using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using TavoSoft.App.Common.Options;
using TavoSoft.App.Common.Time;
using TavoSoft.App.Data;
using TavoSoft.App.Data.Entities;

namespace TavoSoft.App.Common.Jobs;

public sealed record MaintenanceCleanupSummary(
    int DeletedTokens,
    int DeletedOutboxItems,
    int DeletedErrorLogs,
    int DeletedThirdPartyApiLogs = 0);

/// <summary>
/// Removes expired/consumed action tokens, aged sent outbox rows, expired 5xx error logs,
/// and aged 3rd-party API logs so single-VPS PostgreSQL storage stays lean without manual intervention.
/// </summary>
public sealed class MaintenanceCleanupService(
    AppDbContext dbContext,
    IOptions<MaintenanceOptions> options,
    IClock clock)
{
    public async Task<MaintenanceCleanupSummary> RunCleanupAsync(CancellationToken cancellationToken = default)
    {
        MaintenanceOptions config = options.Value;
        DateTimeOffset now = clock.UtcNow;

        DateTimeOffset tokenCutoff = now.AddDays(-config.TokenRetentionDays);
        DateTimeOffset outboxCutoff = now.AddDays(-config.SentOutboxRetentionDays);
        DateTimeOffset errorLogCutoff = now.AddDays(-config.ErrorLogRetentionDays);
        DateTimeOffset apiLogCutoff = now.AddDays(-config.ThirdPartyApiLogRetentionDays);

        int deletedTokens = await dbContext.UserActionTokens
            .Where(t => (t.UsedAtUtc != null && t.UsedAtUtc < tokenCutoff)
                     || (t.UsedAtUtc == null && t.ExpiresAtUtc < tokenCutoff))
            .ExecuteDeleteAsync(cancellationToken);

        int deletedOutbox = await dbContext.EmailOutbox
            .Where(o => o.Status == EmailOutboxStatus.Sent
                     && o.SentAtUtc != null
                     && o.SentAtUtc < outboxCutoff)
            .ExecuteDeleteAsync(cancellationToken);

        int deletedErrorLogs = await dbContext.ErrorLogs
            .Where(e => e.OccurredAtUtc < errorLogCutoff)
            .ExecuteDeleteAsync(cancellationToken);

        int deletedApiLogs = await dbContext.ThirdPartyApiLogs
            .Where(l => l.OccurredAtUtc < apiLogCutoff)
            .ExecuteDeleteAsync(cancellationToken);

        return new MaintenanceCleanupSummary(deletedTokens, deletedOutbox, deletedErrorLogs, deletedApiLogs);
    }
}
