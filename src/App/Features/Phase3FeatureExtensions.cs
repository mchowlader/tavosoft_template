using TavoSoft.App.Common.Ui;
using TavoSoft.App.Features.Admin;
using TavoSoft.App.Features.Audit;
using TavoSoft.App.Features.Auth;
using TavoSoft.App.Features.Roles;
using TavoSoft.App.Features.Staff;

namespace TavoSoft.App.Features;

public static class Phase3FeatureExtensions
{
    public static IServiceCollection AddPhase3Features(this IServiceCollection services)
    {
        services.AddScoped<GetOwnerBootstrapStatusHandler>();
        services.AddScoped<GetUserProfileHandler>();
        services.AddScoped<UpdateUserProfileHandler>();
        services.AddScoped<GetStaffDetailHandler>();
        services.AddScoped<GetRoleDetailHandler>();
        services.AddScoped<UpdateRoleWithPermissionsHandler>();
        services.AddScoped<ListErrorLogsHandler>();
        services.AddScoped<GetErrorLogDetailHandler>();
        services.AddScoped<GetAdminDashboardSummaryHandler>();

        return services;
    }

    public static WebApplication UsePhase3MenuRegistry(this WebApplication app)
    {
        MenuRegistry menu = app.Services.GetRequiredService<MenuRegistry>();

        menu.Register(new AdminNavItem(
            Title: "Dashboard",
            Href: "/admin",
            Icon: "dashboard",
            RequiredPermission: null,
            Order: 10,
            ShowInMobileBottomNav: true));

        menu.Register(new AdminNavItem(
            Title: "Staff",
            Href: "/admin/staff",
            Icon: "users",
            RequiredPermission: StaffPermissions.View,
            Order: 20,
            ShowInMobileBottomNav: true));

        menu.Register(new AdminNavItem(
            Title: "Roles",
            Href: "/admin/roles",
            Icon: "shield",
            RequiredPermission: RolesPermissions.View,
            Order: 30,
            ShowInMobileBottomNav: true));

        menu.Register(new AdminNavItem(
            Title: "Audit Logs",
            Href: "/admin/audit",
            Icon: "activity",
            RequiredPermission: AuditPermissions.View,
            Order: 40,
            ShowInMobileBottomNav: false));

        menu.Register(new AdminNavItem(
            Title: "Error Logs",
            Href: "/admin/logs",
            Icon: "alert",
            RequiredPermission: LogsPermissions.View,
            Order: 50,
            ShowInMobileBottomNav: false));

        return app;
    }
}
