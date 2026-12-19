namespace TavoSoft.App.Data.Entities;

public enum EmailOutboxStatus
{
    Pending = 0,
    Sending = 1,
    Sent = 2,
    DeadLetter = 3
}

public sealed class EmailOutboxItem
{
    public Guid Id { get; set; }
    public string ToEmail { get; set; } = string.Empty;
    public string Subject { get; set; } = string.Empty;
    public string ProtectedBody { get; set; } = string.Empty;
    public string? ProtectedHtmlBody { get; set; }
    public EmailOutboxStatus Status { get; set; } = EmailOutboxStatus.Pending;
    public int AttemptCount { get; set; }
    public int MaxAttempts { get; set; } = 5;
    public DateTimeOffset NextAttemptAtUtc { get; set; }
    public DateTimeOffset CreatedAtUtc { get; set; }
    public DateTimeOffset? SentAtUtc { get; set; }
    public string? LastError { get; set; }
}
