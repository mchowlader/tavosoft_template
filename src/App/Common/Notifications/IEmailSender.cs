namespace TavoSoft.App.Common.Notifications;

public sealed record EmailMessage(
    string ToEmail,
    string Subject,
    string Body,
    string? HtmlBody = null);

/// <summary>
/// External boundary interface for transactional emails (invites, password resets, security alerts).
/// </summary>
public interface IEmailSender
{
    Task SendAsync(EmailMessage message, CancellationToken cancellationToken = default);
}
