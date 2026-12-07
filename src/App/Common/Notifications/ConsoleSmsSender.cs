namespace TavoSoft.App.Common.Notifications;

/// <summary>
/// Safe development SMS sender. Never logs SMS body content in Production.
/// </summary>
public sealed partial class ConsoleSmsSender(
    IHostEnvironment environment,
    ILogger<ConsoleSmsSender> logger) : ISmsSender
{
    [LoggerMessage(
        EventId = 2003,
        Level = LogLevel.Information,
        Message = "[DEV SMS] To: {PhoneNumber} | TextLength: {TextLength}")]
    private static partial void LogDevSms(ILogger logger, string phoneNumber, int textLength);

    [LoggerMessage(
        EventId = 2004,
        Level = LogLevel.Warning,
        Message = "No production ISmsSender configured; SMS was not transmitted.")]
    private static partial void LogMissingProductionSmsSender(ILogger logger);

    public Task SendAsync(SmsMessage message, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(message);

        if (environment.IsDevelopment())
        {
            LogDevSms(logger, message.PhoneNumber, message.Text.Length);
        }
        else
        {
            LogMissingProductionSmsSender(logger);
        }

        return Task.CompletedTask;
    }
}
