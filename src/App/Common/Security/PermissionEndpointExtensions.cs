namespace TavoSoft.App.Common.Security;

public static class PermissionEndpointExtensions
{
    public static RouteHandlerBuilder RequirePermission(
        this RouteHandlerBuilder builder,
        string permissionCode)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentException.ThrowIfNullOrWhiteSpace(permissionCode);

        return builder.RequireAuthorization($"{PermissionPolicyNames.Prefix}{permissionCode}");
    }
}
