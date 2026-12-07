namespace TavoSoft.App.Common.Notifications;

public sealed record SmsMessage(string PhoneNumber, string Text);

/// <summary>
/// External boundary interface for transactional SMS (OTP/alerts).
/// </summary>
public interface ISmsSender
{
    Task SendAsync(SmsMessage message, CancellationToken cancellationToken = default);
}
