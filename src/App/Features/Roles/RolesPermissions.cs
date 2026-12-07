using TavoSoft.App.Common.Security;

namespace TavoSoft.App.Features.Roles;

public sealed class RolesPermissions : IPermissionDefinition
{
    public const string View = "roles.view";
    public const string Create = "roles.create";
    public const string Edit = "roles.edit";
    public const string Delete = "roles.delete";

    public static IReadOnlyList<PermissionDescriptor> GetPermissions() =>
    [
        new(View, "roles", "view", "View roles and permission matrix"),
        new(Create, "roles", "create", "Create new custom roles"),
        new(Edit, "roles", "edit", "Edit custom role details and permissions"),
        new(Delete, "roles", "delete", "Delete unused custom roles")
    ];
}
