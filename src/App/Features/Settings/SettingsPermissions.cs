using TavoSoft.App.Common.Security;

namespace TavoSoft.App.Features.Settings;

public sealed class SettingsPermissions : IPermissionDefinition
{
    public const string View = "settings.view";
    public const string Edit = "settings.edit";

    public static IReadOnlyList<PermissionDescriptor> GetPermissions() =>
    [
        new(View, "settings", "view", "View site and contact settings"),
        new(Edit, "settings", "edit", "Update site and contact settings")
    ];
}
