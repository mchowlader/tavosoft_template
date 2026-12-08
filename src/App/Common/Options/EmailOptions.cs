using System.ComponentModel.DataAnnotations;

namespace TavoSoft.App.Common.Options;

/// <summary>
/// Outbound email (SMTP) and public link settings. When <see cref="Host"/> is empty the app falls back to the
/// development console sender, which never transmits email. Keep <see cref="Password"/> in user-secrets or
/// environment variables, never in committed files.
/// </summary>
public sealed class EmailOptions
{
    public const string SectionName = "Email";

    public string Host { get; init; } = string.Empty;

    [Range(1, 65535)]
    public int Port { get; init; } = 587;

    [Range(1, 120)]
    public int TimeoutSeconds { get; init; } = 10;

    public bool UseSsl { get; init; } = true;

    public string UserName { get; init; } = string.Empty;

    public string Password { get; init; } = string.Empty;

    public string FromAddress { get; init; } = string.Empty;

    public string FromName { get; init; } = "TavoSoft";

    /// <summary>
    /// Public site root used to build links inside emails (for example https://app.example.com).
    /// </summary>
    public string PublicBaseUrl { get; init; } = string.Empty;

    public bool IsSmtpConfigured => !string.IsNullOrWhiteSpace(Host);
}
