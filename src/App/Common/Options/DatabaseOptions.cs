using System.ComponentModel.DataAnnotations;

namespace TavoSoft.App.Common.Options;

public sealed class DatabaseOptions
{
    public const string SectionName = "Database";

    [Required(AllowEmptyStrings = false, ErrorMessage = "Database:ConnectionString is required.")]
    public string ConnectionString { get; init; } = string.Empty;

    /// <summary>
    /// Disabled by default to prevent accidental automatic schema changes in production.
    /// </summary>
    public bool AutoMigrate { get; init; }

    [Range(0, 10)]
    public int MaxRetryCount { get; init; } = 3;

    [Range(5, 300)]
    public int CommandTimeoutSeconds { get; init; } = 30;

    public bool SyncPermissionsOnStartup { get; init; } = true;
}
