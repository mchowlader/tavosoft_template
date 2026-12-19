using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TavoSoft.App.Data.Entities;

namespace TavoSoft.App.Data.Configurations;

public sealed class ThirdPartyApiLogConfig : IEntityTypeConfiguration<ThirdPartyApiLog>
{
    public const int MaxHeaderLength = 4000;
    public const int MaxPayloadLength = 16384;

    public void Configure(EntityTypeBuilder<ThirdPartyApiLog> builder)
    {
        builder.ToTable("third_party_api_logs");

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();

        builder.Property(x => x.OccurredAtUtc).IsRequired();
        builder.Property(x => x.Direction)
            .HasConversion<string>()
            .HasMaxLength(16)
            .IsRequired();

        builder.Property(x => x.ApiName).HasMaxLength(100).IsRequired();
        builder.Property(x => x.Operation).HasMaxLength(100).IsRequired();
        builder.Property(x => x.HttpMethod).HasMaxLength(16).IsRequired();
        builder.Property(x => x.Endpoint).HasMaxLength(512).IsRequired();
        builder.Property(x => x.RequestHeaders).HasMaxLength(MaxHeaderLength);
        builder.Property(x => x.RequestPayload).HasMaxLength(MaxPayloadLength);
        builder.Property(x => x.ResponseHeaders).HasMaxLength(MaxHeaderLength);
        builder.Property(x => x.ResponsePayload).HasMaxLength(MaxPayloadLength);
        builder.Property(x => x.IsSuccess).IsRequired();
        builder.Property(x => x.TargetIdentifier).HasMaxLength(128);
        builder.Property(x => x.ExternalReferenceId).HasMaxLength(128);
        builder.Property(x => x.ErrorCode).HasMaxLength(64);
        builder.Property(x => x.ErrorMessage).HasMaxLength(1000);
        builder.Property(x => x.DurationMs).IsRequired();
        builder.Property(x => x.CorrelationId).HasMaxLength(128).IsRequired();
        builder.Property(x => x.ClientIp).HasColumnType("inet");

        builder.HasIndex(x => x.OccurredAtUtc);
        builder.HasIndex(x => new { x.ApiName, x.OccurredAtUtc });
        builder.HasIndex(x => new { x.IsSuccess, x.OccurredAtUtc });
        builder.HasIndex(x => x.CorrelationId);
        builder.HasIndex(x => x.TargetIdentifier);
        builder.HasIndex(x => x.ExternalReferenceId);
        builder.HasIndex(x => x.ActorUserId);
    }
}
