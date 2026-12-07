using TavoSoft.App.Common.Security;

namespace TavoSoft.App.Features.Staff;

public sealed class StaffPermissions : IPermissionDefinition
{
    public const string View = "staff.view";
    public const string Create = "staff.create";
    public const string Edit = "staff.edit";
    public const string Disable = "staff.disable";
    public const string AssignRoles = "staff.assign_roles";

    public static IReadOnlyList<PermissionDescriptor> GetPermissions() =>
    [
        new(View, "staff", "view", "View staff users list and details"),
        new(Create, "staff", "create", "Invite new staff users"),
        new(Edit, "staff", "edit", "Edit staff user details"),
        new(Disable, "staff", "disable", "Disable or enable staff user accounts"),
        new(AssignRoles, "staff", "assign_roles", "Assign roles to staff users")
    ];
}
