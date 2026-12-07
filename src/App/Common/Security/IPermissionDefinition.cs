namespace TavoSoft.App.Common.Security;

/// <summary>
/// Marker interface implemented by each feature's &lt;Feature&gt;Permissions class.
/// </summary>
public interface IPermissionDefinition
{
    static abstract IReadOnlyList<PermissionDescriptor> GetPermissions();
}
