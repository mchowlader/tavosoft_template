using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using TavoSoft.App.Common.Time;
using TavoSoft.App.Data;
using TavoSoft.App.Data.Entities;

namespace TavoSoft.App.Common.Notifications;

public sealed partial class EmailOutboxService(
    AppDbContext dbContext,
    IEmailSender emailSender,
    IDataProtectionProvider dataProtectionProvider,
    IClock clock,
    ILogger<EmailOutboxService> logger) : IEmailOutbox
{
    private const string ProtectorPurpose = "TavoSoft.EmailOutbox.v1";
    private const int DefaultMaxAttempts = 5;

    private readonly IDataProtector _protector = dataProtectionProvider.CreateProtector(ProtectorPurpose);

    [LoggerMessage(
        EventId = 2010,
        Level = LogLevel.Warning,
        Message = "Outbox email {OutboxId} delivery failed on attempt {AttemptCount}/{MaxAttempts}; scheduled retry at {NextAttemptAtUtc}.")]
    private static partial void LogRetryScheduled(
        ILogger logger,
        Exception exception,
        Guid outboxId,
        int attemptCount,
        int maxAttempts,
        DateTimeOffset nextAttemptAtUtc);

    [LoggerMessage(
        EventId = 2011,
        Level = LogLevel.Error,
        Message = "Outbox email {OutboxId} moved to DeadLetter after {AttemptCount} failed attempts.")]
    private static partial void LogDeadLetter(
        ILogger logger,
        Exception exception,
        Guid outboxId,
        int attemptCount);

    public async Task<Guid> EnqueueAsync(EmailMessage message, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(message);

        EmailOutboxItem item = CreateItem(message, clock.UtcNow);
        dbContext.EmailOutbox.Add(item);
        await dbContext.SaveChangesAsync(cancellationToken);
        return item.Id;
    }

    public async Task<EmailOutboxDispatchResult> EnqueueAndTrySendAsync(
        EmailMessage message,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(message);

        DateTimeOffset now = clock.UtcNow;
        EmailOutboxItem item = CreateItem(message, now, EmailOutboxStatus.Sending, nextAttemptAtUtc: now.AddMinutes(5));
        dbContext.EmailOutbox.Add(item);
        await dbContext.SaveChangesAsync(cancellationToken);

        try
        {
            await emailSender.SendAsync(message, cancellationToken);

            DateTimeOffset sentAt = clock.UtcNow;
            await dbContext.EmailOutbox
                .Where(x => x.Id == item.Id && x.Status == EmailOutboxStatus.Sending)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(x => x.Status, EmailOutboxStatus.Sent)
                    .SetProperty(x => x.AttemptCount, 1)
                    .SetProperty(x => x.SentAtUtc, sentAt)
                    .SetProperty(x => x.ProtectedBody, string.Empty)
                    .SetProperty(x => x.ProtectedHtmlBody, (string?)null)
                    .SetProperty(x => x.LastError, (string?)null),
                    CancellationToken.None);

            return new EmailOutboxDispatchResult(item.Id, SentImmediately: true);
        }
        catch (OperationCanceledException)
        {
            // Caller disconnected/cancelled during initial send: release row to Pending immediately for background delivery.
            await dbContext.EmailOutbox
                .Where(x => x.Id == item.Id && x.Status == EmailOutboxStatus.Sending)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(x => x.Status, EmailOutboxStatus.Pending)
                    .SetProperty(x => x.NextAttemptAtUtc, clock.UtcNow),
                    CancellationToken.None);

            return new EmailOutboxDispatchResult(item.Id, SentImmediately: false);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            DateTimeOffset nextAttempt = clock.UtcNow.Add(GetBackoffDelay(1));
            string truncatedError = TruncateError(ex.Message);

            await dbContext.EmailOutbox
                .Where(x => x.Id == item.Id && x.Status == EmailOutboxStatus.Sending)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(x => x.Status, EmailOutboxStatus.Pending)
                    .SetProperty(x => x.AttemptCount, 1)
                    .SetProperty(x => x.NextAttemptAtUtc, nextAttempt)
                    .SetProperty(x => x.LastError, truncatedError),
                    CancellationToken.None);

            LogRetryScheduled(logger, ex, item.Id, 1, item.MaxAttempts, nextAttempt);
            return new EmailOutboxDispatchResult(item.Id, SentImmediately: false);
        }
    }

    public async Task<int> ProcessDueBatchAsync(int batchSize = 20, CancellationToken cancellationToken = default)
    {
        int clampedBatch = Math.Clamp(batchSize, 1, 100);
        DateTimeOffset now = clock.UtcNow;

        List<Guid> dueIds = await dbContext.EmailOutbox
            .AsNoTracking()
            .Where(x => (x.Status == EmailOutboxStatus.Pending || x.Status == EmailOutboxStatus.Sending)
                     && x.NextAttemptAtUtc <= now)
            .OrderBy(x => x.NextAttemptAtUtc)
            .ThenBy(x => x.Id)
            .Select(x => x.Id)
            .Take(clampedBatch)
            .ToListAsync(cancellationToken);

        int sentCount = 0;

        foreach (Guid id in dueIds)
        {
            cancellationToken.ThrowIfCancellationRequested();

            DateTimeOffset claimLeaseUntil = clock.UtcNow.AddMinutes(5);

            // Atomic claim with lease prevents duplicate sends and allows stale Sending rows to recover after crash.
            int claimed = await dbContext.EmailOutbox
                .Where(x => x.Id == id
                         && (x.Status == EmailOutboxStatus.Pending || x.Status == EmailOutboxStatus.Sending)
                         && x.NextAttemptAtUtc <= now)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(x => x.Status, EmailOutboxStatus.Sending)
                    .SetProperty(x => x.NextAttemptAtUtc, claimLeaseUntil),
                    cancellationToken);

            if (claimed == 0)
            {
                continue;
            }

            EmailOutboxItem? item = await dbContext.EmailOutbox
                .AsNoTracking()
                .SingleOrDefaultAsync(x => x.Id == id, cancellationToken);

            if (item is null)
            {
                continue;
            }

            int nextAttemptNumber = item.AttemptCount + 1;

            try
            {
                string body = _protector.Unprotect(item.ProtectedBody);
                string? htmlBody = item.ProtectedHtmlBody is null
                    ? null
                    : _protector.Unprotect(item.ProtectedHtmlBody);

                await emailSender.SendAsync(
                    new EmailMessage(item.ToEmail, item.Subject, body, htmlBody),
                    cancellationToken);

                DateTimeOffset sentAt = clock.UtcNow;
                await dbContext.EmailOutbox
                    .Where(x => x.Id == item.Id && x.Status == EmailOutboxStatus.Sending)
                    .ExecuteUpdateAsync(s => s
                        .SetProperty(x => x.Status, EmailOutboxStatus.Sent)
                        .SetProperty(x => x.AttemptCount, nextAttemptNumber)
                        .SetProperty(x => x.SentAtUtc, sentAt)
                        .SetProperty(x => x.ProtectedBody, string.Empty)
                        .SetProperty(x => x.ProtectedHtmlBody, (string?)null)
                        .SetProperty(x => x.LastError, (string?)null),
                        CancellationToken.None);

                sentCount++;
            }
            catch (OperationCanceledException)
            {
                // Host shutdown interrupted send: release claim back to Pending so next boot retries immediately.
                await dbContext.EmailOutbox
                    .Where(x => x.Id == item.Id && x.Status == EmailOutboxStatus.Sending)
                    .ExecuteUpdateAsync(s => s
                        .SetProperty(x => x.Status, EmailOutboxStatus.Pending)
                        .SetProperty(x => x.NextAttemptAtUtc, clock.UtcNow),
                        CancellationToken.None);
                throw;
            }
            catch (CryptographicException ex)
            {
                string errorText = TruncateError(ex.Message);
                await dbContext.EmailOutbox
                    .Where(x => x.Id == item.Id && x.Status == EmailOutboxStatus.Sending)
                    .ExecuteUpdateAsync(s => s
                        .SetProperty(x => x.Status, EmailOutboxStatus.DeadLetter)
                        .SetProperty(x => x.AttemptCount, nextAttemptNumber)
                        .SetProperty(x => x.LastError, errorText),
                        CancellationToken.None);

                LogDeadLetter(logger, ex, item.Id, nextAttemptNumber);
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                bool exhausted = nextAttemptNumber >= item.MaxAttempts;
                EmailOutboxStatus nextStatus = exhausted ? EmailOutboxStatus.DeadLetter : EmailOutboxStatus.Pending;
                DateTimeOffset nextRetry = clock.UtcNow.Add(GetBackoffDelay(nextAttemptNumber));
                string errorText = TruncateError(ex.Message);

                await dbContext.EmailOutbox
                    .Where(x => x.Id == item.Id && x.Status == EmailOutboxStatus.Sending)
                    .ExecuteUpdateAsync(s => s
                        .SetProperty(x => x.Status, nextStatus)
                        .SetProperty(x => x.AttemptCount, nextAttemptNumber)
                        .SetProperty(x => x.NextAttemptAtUtc, nextRetry)
                        .SetProperty(x => x.LastError, errorText),
                        CancellationToken.None);

                if (exhausted)
                {
                    LogDeadLetter(logger, ex, item.Id, nextAttemptNumber);
                }
                else
                {
                    LogRetryScheduled(logger, ex, item.Id, nextAttemptNumber, item.MaxAttempts, nextRetry);
                }
            }
        }

        return sentCount;
    }

    private EmailOutboxItem CreateItem(
        EmailMessage message,
        DateTimeOffset now,
        EmailOutboxStatus initialStatus = EmailOutboxStatus.Pending,
        DateTimeOffset? nextAttemptAtUtc = null) => new()
    {
        Id = Guid.CreateVersion7(),
        ToEmail = message.ToEmail.Trim(),
        Subject = message.Subject.Length > 250 ? message.Subject[..250] : message.Subject,
        ProtectedBody = _protector.Protect(message.Body),
        ProtectedHtmlBody = message.HtmlBody is null ? null : _protector.Protect(message.HtmlBody),
        Status = initialStatus,
        AttemptCount = 0,
        MaxAttempts = DefaultMaxAttempts,
        NextAttemptAtUtc = nextAttemptAtUtc ?? now,
        CreatedAtUtc = now
    };

    private static TimeSpan GetBackoffDelay(int attemptCount) => attemptCount switch
    {
        <= 1 => TimeSpan.FromMinutes(1),
        2 => TimeSpan.FromMinutes(5),
        3 => TimeSpan.FromMinutes(15),
        4 => TimeSpan.FromMinutes(60),
        _ => TimeSpan.FromMinutes(180)
    };

    private static string TruncateError(string? message)
    {
        if (string.IsNullOrWhiteSpace(message))
        {
            return "Email delivery failed.";
        }

        string trimmed = message.Trim();
        return trimmed.Length <= 500 ? trimmed : trimmed[..500];
    }
}
