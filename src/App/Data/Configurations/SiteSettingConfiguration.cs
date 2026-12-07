using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TavoSoft.App.Data.Entities;

namespace TavoSoft.App.Data.Configurations;

public sealed class SiteSettingConfiguration : IEntityTypeConfiguration<SiteSetting>
{
    public void Configure(EntityTypeBuilder<SiteSetting> builder)
    {
        builder.ToTable("site_settings");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.BusinessName).HasMaxLength(100).IsRequired();
        builder.Property(x => x.Tagline).HasMaxLength(200).IsRequired();
        builder.Property(x => x.WhatsAppNumber).HasMaxLength(30).IsRequired();
        builder.Property(x => x.SupportEmail).HasMaxLength(150).IsRequired();
        builder.Property(x => x.Address).HasMaxLength(250);
        builder.Property(x => x.CopyrightText).HasMaxLength(120).IsRequired();

        builder.Property(x => x.RowVersion)
            .IsRowVersion();
    }
}
