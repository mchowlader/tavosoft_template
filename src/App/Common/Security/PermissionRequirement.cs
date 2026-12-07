using Microsoft.AspNetCore.Authorization;

namespace TavoSoft.App.Common.Security;

public sealed class PermissionRequirement(string permissionCode) : IAuthorizationRequirement
{
    public string PermissionCode { get; } = permissionCode;
}
