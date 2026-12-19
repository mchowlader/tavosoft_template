using System.ComponentModel.DataAnnotations;

namespace TavoSoft.App.Common.Options;

/// <summary>
/// Controls background outbox retry and database retention cleanup.
/// </summary>
public sealed class MaintenanceOptions
{
    public const string SectionName = "Maintenance";

    public bool EnableBackgroundWorker { get; init; } = true;

    [Range(5, 3600)]
    public int OutboxPollSeconds { get; init; } = 30;

    [Range(1, 168)]
    public int CleanupIntervalHours { get; init; } = 6;

    [Range(1, 365)]
    public int TokenRetentionDays { get; init; } = 7;

    [Range(1, 365)]
    public int SentOutboxRetentionDays { get; init; } = 30;

    [Range(7, 3650)]
    public int ErrorLogRetentionDays { get; init; } = 90;

    [Range(7, 3650)]
    public int ThirdPartyApiLogRetentionDays { get; init; } = 90;
}
