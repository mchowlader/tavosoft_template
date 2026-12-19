namespace TavoSoft.App.Common.Notifications;

public sealed record EmailOutboxDispatchResult(Guid OutboxId, bool SentImmediately);

/// <summary>
/// Persists non-secret transactional emails into <c>email_outbox</c> (encrypted at rest via DataProtection)
/// so transient SMTP failures never lose notifications and are automatically retried in the background.
/// </summary>
public interface IEmailOutbox
{
    Task<Guid> EnqueueAsync(EmailMessage message, CancellationToken cancellationToken = default);

    Task<EmailOutboxDispatchResult> EnqueueAndTrySendAsync(
        EmailMessage message,
        CancellationToken cancellationToken = default);

    Task<int> ProcessDueBatchAsync(int batchSize = 20, CancellationToken cancellationToken = default);
}
