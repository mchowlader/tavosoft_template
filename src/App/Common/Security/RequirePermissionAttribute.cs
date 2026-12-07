using Microsoft.AspNetCore.Authorization;

namespace TavoSoft.App.Common.Security;

public static class PermissionPolicyNames
{
    public const string Prefix = "perm:";
}

/// <summary>
/// Declarative permission requirement attribute for MVC Controllers and endpoints (never checks role names).
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = true, Inherited = true)]
public sealed class RequirePermissionAttribute : AuthorizeAttribute
{
    public RequirePermissionAttribute(string permissionCode)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(permissionCode);
        Policy = $"{PermissionPolicyNames.Prefix}{permissionCode}";
    }
}
