using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TavoSoft.App.Data.Entities;

namespace TavoSoft.App.Data.Configurations;

public sealed class EmailOutboxItemConfig : IEntityTypeConfiguration<EmailOutboxItem>
{
    public void Configure(EntityTypeBuilder<EmailOutboxItem> builder)
    {
        builder.ToTable("email_outbox", t =>
        {
            t.HasCheckConstraint("ck_email_outbox_status_valid", "status IN (0, 1, 2, 3)");
            t.HasCheckConstraint("ck_email_outbox_attempts_non_negative", "attempt_count >= 0 AND max_attempts >= 1");
        });

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();

        builder.Property(x => x.ToEmail).HasMaxLength(256).IsRequired();
        builder.Property(x => x.Subject).HasMaxLength(250).IsRequired();
        builder.Property(x => x.ProtectedBody).IsRequired();
        builder.Property(x => x.ProtectedHtmlBody);

        builder.Property(x => x.Status).HasConversion<int>().IsRequired();
        builder.Property(x => x.AttemptCount).IsRequired();
        builder.Property(x => x.MaxAttempts).IsRequired();
        builder.Property(x => x.NextAttemptAtUtc).IsRequired();
        builder.Property(x => x.CreatedAtUtc).IsRequired();
        builder.Property(x => x.SentAtUtc);
        builder.Property(x => x.LastError).HasMaxLength(500);

        builder.HasIndex(x => new { x.Status, x.NextAttemptAtUtc });
        builder.HasIndex(x => x.SentAtUtc);
        builder.HasIndex(x => x.CreatedAtUtc);
    }
}
