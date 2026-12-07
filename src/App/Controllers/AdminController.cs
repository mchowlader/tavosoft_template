 using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TavoSoft.App.Common.Security;
using TavoSoft.App.Common.Ui;
using TavoSoft.App.Features.Admin;
using TavoSoft.App.Features.Audit;
using TavoSoft.App.Features.Roles;
using TavoSoft.App.Features.Staff;
using TavoSoft.App.ViewModels.Admin;
using TavoSoft.Contracts.Features.Admin;

namespace TavoSoft.App.Controllers;

[Authorize(Policy = IdentitySecurityExtensions.StaffOnlyPolicy)]
public sealed class AdminController : Controller
{
    [HttpGet("/admin")]
    public async Task<IActionResult> Dashboard(
        [FromServices] GetAdminDashboardSummaryHandler summaryHandler,
        [FromServices] IPermissionService permissionService,
        CancellationToken cancellationToken)
    {
        Guid userId = User.GetCurrentUserId();
        IReadOnlySet<string> permissions = await permissionService.GetEffectivePermissionsAsync(userId, cancellationToken);

        bool canViewStaff = permissions.Contains(StaffPermissions.View);
        bool canViewRoles = permissions.Contains(RolesPermissions.View);
        bool canViewAudit = permissions.Contains(AuditPermissions.View);
        bool canViewLogs = permissions.Contains(LogsPermissions.View);

        AdminDashboardSummaryDto summary = canViewStaff || canViewRoles || canViewAudit || canViewLogs
            ? await summaryHandler.HandleAsync(cancellationToken)
            : new AdminDashboardSummaryDto(0, 0, 0, 0, 0);

        return View(new AdminDashboardViewModel
        {
            Summary = summary,
            CanViewStaff = canViewStaff,
            CanViewRoles = canViewRoles,
            CanViewAudit = canViewAudit,
            CanViewLogs = canViewLogs
        });
    }
}
