namespace TavoSoft.App.Common.Notifications;

/// <summary>
/// Safe development email sender. Logs recipient and subject only (never secrets or tokens in Production).
/// </summary>
public sealed partial class ConsoleEmailSender(
    IHostEnvironment environment,
    ILogger<ConsoleEmailSender> logger) : IEmailSender
{
    [LoggerMessage(
        EventId = 2001,
        Level = LogLevel.Information,
        Message = "[DEV EMAIL] To: {ToEmail} | Subject: {Subject} | BodyLength: {BodyLength}")]
    private static partial void LogDevEmail(ILogger logger, string toEmail, string subject, int bodyLength);

    [LoggerMessage(
        EventId = 2002,
        Level = LogLevel.Warning,
        Message = "No production IEmailSender configured; email with subject '{Subject}' was not transmitted.")]
    private static partial void LogMissingProductionEmailSender(ILogger logger, string subject);

    public Task SendAsync(EmailMessage message, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(message);

        if (environment.IsDevelopment())
        {
            LogDevEmail(logger, message.ToEmail, message.Subject, message.Body.Length);
        }
        else
        {
            LogMissingProductionEmailSender(logger, message.Subject);
        }

        return Task.CompletedTask;
    }
}
