using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TavoSoft.App.Data.Entities;

namespace TavoSoft.App.Data.Configurations;

public sealed class CategoryConfig : IEntityTypeConfiguration<Category>
{
    public void Configure(EntityTypeBuilder<Category> builder)
    {
        builder.ToTable("categories", t =>
            t.HasCheckConstraint("ck_categories_display_order_non_negative", "display_order >= 0"));

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();

        builder.Property(x => x.Name).HasMaxLength(100).IsRequired();
        builder.Property(x => x.NormalizedName).HasMaxLength(100).IsRequired();
        builder.Property(x => x.Slug).HasMaxLength(120).IsRequired();
        builder.Property(x => x.Description).HasMaxLength(500);
        builder.Property(x => x.DisplayOrder).IsRequired().HasDefaultValue(0);
        builder.Property(x => x.IsActive).IsRequired().HasDefaultValue(true);

        // Explicitly bind to PostgreSQL system column 'xmin' (never override with snake_case 'row_version').
        builder.Property(x => x.RowVersion)
            .HasColumnName("xmin")
            .HasColumnType("xid")
            .IsRowVersion();

        builder.Property(x => x.CreatedAtUtc).IsRequired();
        builder.Property(x => x.IsDeleted).IsRequired().HasDefaultValue(false);

        builder.HasIndex(x => x.NormalizedName)
            .IsUnique()
            .HasDatabaseName("ux_categories_normalized_name_active")
            .HasFilter("is_deleted = false");

        builder.HasIndex(x => x.Slug)
            .IsUnique()
            .HasDatabaseName("ux_categories_slug_active")
            .HasFilter("is_deleted = false");

        builder.HasIndex(x => new { x.IsDeleted, x.IsActive, x.DisplayOrder, x.Name })
            .HasDatabaseName("ix_categories_active_order_name");

        builder.HasIndex(x => new { x.IsDeleted, x.CreatedAtUtc })
            .HasDatabaseName("ix_categories_created_at_utc");
    }
}
