namespace TavoSoft.App.Data.Entities;

public sealed class RolePermission
{
    public Guid RoleId { get; set; }
    public AppRole Role { get; set; } = null!;

    public string PermissionCode { get; set; } = string.Empty;
    public Permission Permission { get; set; } = null!;
}
