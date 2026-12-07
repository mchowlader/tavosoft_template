using Microsoft.AspNetCore.Mvc;
using TavoSoft.App.Common.Security;

namespace TavoSoft.App.Common.Ui;

public sealed record AdminSidebarViewModel(
    string Variant,
    string CurrentPath,
    IReadOnlyList<AdminNavItem> Items);

public sealed class AdminSidebarViewComponent(
    MenuRegistry menuRegistry,
    IPermissionService permissionService) : ViewComponent
{
    public async Task<IViewComponentResult> InvokeAsync(string variant = "sidebar")
    {
        Guid userId = HttpContext.User.GetCurrentUserId();
        IReadOnlySet<string> effectivePermissions = userId == Guid.Empty
            ? new HashSet<string>(StringComparer.Ordinal)
            : await permissionService.GetEffectivePermissionsAsync(userId, HttpContext.RequestAborted);

        IReadOnlyList<AdminNavItem> visibleItems = menuRegistry
            .GetAllOrdered()
            .Where(item => string.IsNullOrWhiteSpace(item.RequiredPermission)
                           || effectivePermissions.Contains(item.RequiredPermission))
            .ToArray();

        if (string.Equals(variant, "bottom", StringComparison.OrdinalIgnoreCase))
        {
            visibleItems = visibleItems.Where(i => i.ShowInMobileBottomNav).Take(4).ToArray();
        }

        string currentPath = HttpContext.Request.Path.Value ?? "/";
        return View("Default", new AdminSidebarViewModel(variant, currentPath, visibleItems));
    }
}
