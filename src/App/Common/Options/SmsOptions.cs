using System.ComponentModel.DataAnnotations;

namespace TavoSoft.App.Common.Options;

/// <summary>
/// Configuration for pluggable transactional SMS providers.
/// Keep ApiKey in user-secrets or environment variables (Sms__ApiKey), never in committed appsettings files.
/// </summary>
public sealed class SmsOptions
{
    public const string SectionName = "Sms";
    public const string DefaultProvider = "Database";

    /// <summary>
    /// Active provider name matching <c>ISmsProvider.ProviderName</c> (e.g., "Database", "SmsNetBd").
    /// </summary>
    [Required]
    [StringLength(64)]
    public string Provider { get; init; } = DefaultProvider;

    [Required]
    [StringLength(256)]
    public string BaseUrl { get; init; } = "https://api.sms.net.bd";

    [StringLength(256)]
    public string ApiKey { get; init; } = string.Empty;

    [StringLength(64)]
    public string SenderId { get; init; } = string.Empty;

    [StringLength(64)]
    public string ContentId { get; init; } = string.Empty;

    [Range(2, 120)]
    public int TimeoutSeconds { get; init; } = 15;
}
