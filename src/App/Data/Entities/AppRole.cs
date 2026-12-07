using Microsoft.AspNetCore.Identity;

namespace TavoSoft.App.Data.Entities;

public sealed class AppRole : IdentityRole<Guid>, IAuditableEntity
{
    public string? Description { get; set; }
    public bool IsSystem { get; set; }

    public Guid? CreatedBy { get; set; }
    public DateTimeOffset CreatedAtUtc { get; set; }
    public Guid? UpdatedBy { get; set; }
    public DateTimeOffset? UpdatedAtUtc { get; set; }

    public ICollection<RolePermission> RolePermissions { get; } = [];
}
