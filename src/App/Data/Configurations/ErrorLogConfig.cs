using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TavoSoft.App.Data.Entities;

namespace TavoSoft.App.Data.Configurations;

public sealed class ErrorLogConfig : IEntityTypeConfiguration<ErrorLog>
{
    public void Configure(EntityTypeBuilder<ErrorLog> builder)
    {
        builder.ToTable("error_logs");

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();

        builder.Property(x => x.OccurredAtUtc).IsRequired();
        builder.Property(x => x.RequestId).HasMaxLength(128).IsRequired();
        builder.Property(x => x.HttpMethod).HasMaxLength(16).IsRequired();
        builder.Property(x => x.RequestPath).HasMaxLength(512).IsRequired();
        builder.Property(x => x.QueryString).HasMaxLength(1024);
        builder.Property(x => x.ClientIp).HasColumnType("inet");
        builder.Property(x => x.ExceptionType).HasMaxLength(256).IsRequired();
        builder.Property(x => x.Message).HasMaxLength(2000).IsRequired();
        builder.Property(x => x.StackTrace).HasMaxLength(16000);
        builder.Property(x => x.StatusCode).IsRequired();

        builder.HasIndex(x => x.OccurredAtUtc);
        builder.HasIndex(x => x.RequestId);
    }
}
