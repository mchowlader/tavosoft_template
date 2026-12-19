using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TavoSoft.App.Data.Entities;

namespace TavoSoft.App.Data.Configurations;

public sealed class AppUserConfig : IEntityTypeConfiguration<AppUser>
{
    public void Configure(EntityTypeBuilder<AppUser> builder)
    {
        builder.ToTable("users", t =>
            t.HasCheckConstraint("ck_users_user_type_valid", "user_type IN (1, 2)"));

        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.FullName).HasMaxLength(150).IsRequired();
        builder.Property(x => x.UserType).HasConversion<int>().IsRequired();
        builder.Property(x => x.IsActive).IsRequired().HasDefaultValue(true);
        builder.Property(x => x.LastLoginAtUtc);

        builder.Property(x => x.CreatedAtUtc).IsRequired();

        builder.HasIndex(x => x.UserType);
        builder.HasIndex(x => x.IsActive);
        builder.HasIndex(x => x.CreatedAtUtc);
        builder.HasIndex(x => x.LastLoginAtUtc);
    }
}
