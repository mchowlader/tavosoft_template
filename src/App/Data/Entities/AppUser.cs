using Microsoft.AspNetCore.Identity;

namespace TavoSoft.App.Data.Entities;

public sealed class AppUser : IdentityUser<Guid>, IAuditableEntity
{
    public string FullName { get; set; } = string.Empty;
    public UserType UserType { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTimeOffset? LastLoginAtUtc { get; set; }

    public Guid? CreatedBy { get; set; }
    public DateTimeOffset CreatedAtUtc { get; set; }
    public Guid? UpdatedBy { get; set; }
    public DateTimeOffset? UpdatedAtUtc { get; set; }
}
