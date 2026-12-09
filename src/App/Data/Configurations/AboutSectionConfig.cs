using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TavoSoft.App.Data.Entities;

namespace TavoSoft.App.Data.Configurations;

public sealed class AboutSectionConfig : IEntityTypeConfiguration<AboutSection>
{
    public void Configure(EntityTypeBuilder<AboutSection> builder)
    {
        builder.ToTable("about_sections", t =>
            t.HasCheckConstraint("ck_about_sections_display_order_non_negative", "display_order >= 0"));

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();

        builder.Property(x => x.Title).HasMaxLength(120).IsRequired();
        builder.Property(x => x.Badge).HasMaxLength(60);
        builder.Property(x => x.Body).HasMaxLength(4000).IsRequired();
        builder.Property(x => x.ImagePath).HasMaxLength(260);
        builder.Property(x => x.ImageAlignment).HasMaxLength(10).IsRequired().HasDefaultValue("Right");
        builder.Property(x => x.DisplayOrder).IsRequired().HasDefaultValue(0);
        builder.Property(x => x.IsActive).IsRequired().HasDefaultValue(true);

        // Explicitly bind to PostgreSQL system column 'xmin' (never override with snake_case 'row_version').
        builder.Property(x => x.RowVersion)
            .HasColumnName("xmin")
            .HasColumnType("xid")
            .IsRowVersion();

        builder.Property(x => x.CreatedAtUtc).IsRequired();
        builder.Property(x => x.IsDeleted).IsRequired().HasDefaultValue(false);

        builder.HasIndex(x => new { x.IsDeleted, x.IsActive, x.DisplayOrder })
            .HasDatabaseName("ix_about_sections_active_order");
    }
}
