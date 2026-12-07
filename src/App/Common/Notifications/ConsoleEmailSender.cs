namespace TavoSoft.App.Common.Notifications;

/// <summary>
/// Development fallback used when no SMTP host is configured. In Development the full message (including the
/// invite or reset link) is written to the console so a developer can complete the flow; outside Development
/// nothing sensitive is logged and a warning explains that no email was transmitted.
/// </summary>
public sealed partial class ConsoleEmailSender(
    IHostEnvironment environment,
    ILogger<ConsoleEmailSender> logger) : IEmailSender
{
    [LoggerMessage(
        EventId = 2001,
        Level = LogLevel.Information,
        Message = "[DEV EMAIL] To: {ToEmail} | Subject: {Subject}{NewLine}{Body}")]
    private static partial void LogDevEmail(ILogger logger, string toEmail, string subject, string newLine, string body);

    [LoggerMessage(
        EventId = 2002,
        Level = LogLevel.Warning,
        Message = "No SMTP host configured (Email:Host); email with subject '{Subject}' was not transmitted.")]
    private static partial void LogMissingProductionEmailSender(ILogger logger, string subject);

    public Task SendAsync(EmailMessage message, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(message);

        if (environment.IsDevelopment())
        {
            LogDevEmail(logger, message.ToEmail, message.Subject, Environment.NewLine, message.Body);
        }
        else
        {
            LogMissingProductionEmailSender(logger, message.Subject);
        }

        return Task.CompletedTask;
    }
}
