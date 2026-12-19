using Microsoft.Extensions.Options;
using TavoSoft.App.Common.Notifications;
using TavoSoft.App.Common.Options;
using TavoSoft.App.Common.Time;

namespace TavoSoft.App.Common.Jobs;

/// <summary>
/// Lightweight background worker that drains due outbox emails and periodically cleans up expired tokens and old logs.
/// </summary>
public sealed partial class PlatformMaintenanceWorker(
    IServiceScopeFactory scopeFactory,
    IOptions<MaintenanceOptions> options,
    IClock clock,
    ILogger<PlatformMaintenanceWorker> logger) : BackgroundService
{
    [LoggerMessage(
        EventId = 2101,
        Level = LogLevel.Information,
        Message = "Maintenance cleanup removed {Tokens} tokens, {Outbox} sent outbox rows, and {Errors} error logs.")]
    private static partial void LogCleanupSummary(ILogger logger, int tokens, int outbox, int errors);

    [LoggerMessage(
        EventId = 2102,
        Level = LogLevel.Error,
        Message = "Background maintenance iteration failed; will retry on next tick.")]
    private static partial void LogWorkerFailure(ILogger logger, Exception exception);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        MaintenanceOptions config = options.Value;
        if (!config.EnableBackgroundWorker)
        {
            return;
        }

        DateTimeOffset nextCleanupUtc = clock.UtcNow.AddMinutes(5);
        using PeriodicTimer timer = new(TimeSpan.FromSeconds(config.OutboxPollSeconds));

        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await using AsyncServiceScope scope = scopeFactory.CreateAsyncScope();

                IEmailOutbox outbox = scope.ServiceProvider.GetRequiredService<IEmailOutbox>();
                await outbox.ProcessDueBatchAsync(batchSize: 20, stoppingToken);

                if (clock.UtcNow >= nextCleanupUtc)
                {
                    MaintenanceCleanupService cleanup = scope.ServiceProvider.GetRequiredService<MaintenanceCleanupService>();
                    MaintenanceCleanupSummary summary = await cleanup.RunCleanupAsync(stoppingToken);
                    if (summary.DeletedTokens > 0 || summary.DeletedOutboxItems > 0 || summary.DeletedErrorLogs > 0)
                    {
                        LogCleanupSummary(logger, summary.DeletedTokens, summary.DeletedOutboxItems, summary.DeletedErrorLogs);
                    }

                    nextCleanupUtc = clock.UtcNow.AddHours(config.CleanupIntervalHours);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                LogWorkerFailure(logger, ex);
            }
        }
    }
}
