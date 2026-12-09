using TavoSoft.App.Common.Security;

namespace TavoSoft.App.Features.About;

public sealed class AboutPermissions : IPermissionDefinition
{
    public const string View = "about.view";
    public const string Create = "about.create";
    public const string Edit = "about.edit";
    public const string Delete = "about.delete";

    public static IReadOnlyList<PermissionDescriptor> GetPermissions() =>
    [
        new(View, "about", "view", "View About page sections"),
        new(Create, "about", "create", "Create About page sections"),
        new(Edit, "about", "edit", "Edit About page sections"),
        new(Delete, "about", "delete", "Delete About page sections")
    ];
}
