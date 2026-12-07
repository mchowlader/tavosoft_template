using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using TavoSoft.App.Data.Entities;

namespace TavoSoft.App.Common.Security;

public sealed class PermissionAuthorizationHandler(
    IPermissionService permissionService) : AuthorizationHandler<PermissionRequirement>
{
    protected override async Task HandleRequirementAsync(
        AuthorizationHandlerContext context,
        PermissionRequirement requirement)
    {
        if (context.User.Identity is not { IsAuthenticated: true })
        {
            return;
        }

        // Only Staff users may ever hold feature permissions.
        string? rawUserType = context.User.FindFirstValue(TavoSoftClaimTypes.UserType);
        if (!string.Equals(rawUserType, nameof(UserType.Staff), StringComparison.Ordinal))
        {
            return;
        }

        string? rawUserId = context.User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (!Guid.TryParse(rawUserId, out Guid userId))
        {
            return;
        }

        bool allowed = await permissionService.HasPermissionAsync(userId, requirement.PermissionCode);
        if (allowed)
        {
            context.Succeed(requirement);
        }
    }
}
