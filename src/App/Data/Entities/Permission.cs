namespace TavoSoft.App.Data.Entities;

public sealed class Permission
{
    public string Code { get; set; } = string.Empty;
    public string Feature { get; set; } = string.Empty;
    public string Action { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;

    public ICollection<RolePermission> RolePermissions { get; } = [];
}
