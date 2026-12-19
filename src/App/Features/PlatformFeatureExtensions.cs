using TavoSoft.App.Common.Ui;
using TavoSoft.App.Features.About;
using TavoSoft.App.Features.Admin;
using TavoSoft.App.Features.Audit;
using TavoSoft.App.Features.Auth;
using TavoSoft.App.Features.Categories;
using TavoSoft.App.Features.Contacts;
using TavoSoft.App.Features.Customers;
using TavoSoft.App.Features.Roles;
using TavoSoft.App.Features.Settings;
using TavoSoft.App.Features.Staff;

namespace TavoSoft.App.Features;

public static class PlatformFeatureExtensions
{
    public static IServiceCollection AddIdentityAndAdminFeatures(this IServiceCollection services)
    {
        // Audit, Error & Third-Party API Logs
        services.AddScoped<IAuditWriter, AuditWriter>();
        services.AddScoped<ListAuditLogsHandler>();
        services.AddScoped<ListErrorLogsHandler>();
        services.AddScoped<GetErrorLogDetailHandler>();
        services.AddScoped<ListThirdPartyApiLogsHandler>();
        services.AddScoped<GetThirdPartyApiLogDetailHandler>();
        services.AddScoped<SendTestSmsHandler>();

        // Auth, Onboarding & Account Profile
        services.AddScoped<GetOwnerBootstrapStatusHandler>();
        services.AddScoped<BootstrapOwnerHandler>();
        services.AddScoped<AuthenticateUserHandler>();
        services.AddScoped<RegisterVisitorHandler>();
        services.AddScoped<GetUserProfileHandler>();
        services.AddScoped<UpdateUserProfileHandler>();
        services.AddScoped<ChangePasswordHandler>();
        services.AddScoped<ForgotPasswordHandler>();
        services.AddScoped<ResetPasswordHandler>();

        // Admin Dashboard
        services.AddScoped<GetAdminDashboardSummaryHandler>();

        // Staff Lifecycle
        services.AddScoped<InviteStaffHandler>();
        services.AddScoped<ResendStaffInviteHandler>();
        services.AddScoped<UpdateStaffHandler>();
        services.AddScoped<AcceptStaffInviteHandler>();
        services.AddScoped<ListStaffHandler>();
        services.AddScoped<GetStaffDetailHandler>();
        services.AddScoped<ToggleStaffStatusHandler>();
        services.AddScoped<UpdateStaffRolesHandler>();

        // Customer Directory
        services.AddScoped<ListCustomersHandler>();
        services.AddScoped<GetCustomerDetailHandler>();
        services.AddScoped<ToggleCustomerStatusHandler>();

        // Dynamic Roles & Permissions
        services.AddScoped<ListRolesHandler>();
        services.AddScoped<GetRoleDetailHandler>();
        services.AddScoped<ListPermissionGroupsHandler>();
        services.AddScoped<CreateRoleHandler>();
        services.AddScoped<UpdateRoleHandler>();
        services.AddScoped<UpdateRoleWithPermissionsHandler>();
        services.AddScoped<DeleteRoleHandler>();
        services.AddScoped<SetRolePermissionsHandler>();

        return services;
    }

    public static IServiceCollection AddReferenceCatalogFeatures(this IServiceCollection services)
    {
        services.AddScoped<ListCategoriesHandler>();
        services.AddScoped<GetCategoryHandler>();
        services.AddScoped<CreateCategoryHandler>();
        services.AddScoped<UpdateCategoryHandler>();
        services.AddScoped<DeleteCategoryHandler>();

        return services;
    }

    public static IServiceCollection AddPublicSiteFeatures(this IServiceCollection services)
    {
        services.AddScoped<GetSiteSettingsHandler>();
        services.AddScoped<UpdateSiteSettingsHandler>();
        services.AddScoped<RemoveSiteLogoHandler>();
        services.AddScoped<SubmitContactHandler>();
        services.AddScoped<ListContactsHandler>();

        services.AddScoped<ListPublicAboutSectionsHandler>();
        services.AddScoped<ListAboutSectionsHandler>();
        services.AddScoped<GetAboutSectionHandler>();
        services.AddScoped<CreateAboutSectionHandler>();
        services.AddScoped<UpdateAboutSectionHandler>();
        services.AddScoped<DeleteAboutSectionHandler>();

        return services;
    }

    public static WebApplication UseCoreAdminMenuRegistry(this WebApplication app)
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
            Title: "Customers",
            Href: "/admin/customers",
            Icon: "users",
            RequiredPermission: CustomersPermissions.View,
            Order: 25,
            ShowInMobileBottomNav: false));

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

        menu.Register(new AdminNavItem(
            Title: "ThirdPartyApiLogs",
            Href: "/admin/api-logs",
            Icon: "globe",
            RequiredPermission: LogsPermissions.View,
            Order: 52,
            ShowInMobileBottomNav: false));

        return app;
    }

    public static WebApplication UseReferenceCatalogMenuRegistry(this WebApplication app)
    {
        MenuRegistry menu = app.Services.GetRequiredService<MenuRegistry>();

        menu.Register(new AdminNavItem(
            Title: "Categories",
            Href: "/admin/categories",
            Icon: "folder",
            RequiredPermission: CategoriesPermissions.View,
            Order: 15,
            ShowInMobileBottomNav: true));

        return app;
    }

    public static WebApplication UsePublicSiteMenuRegistry(this WebApplication app)
    {
        MenuRegistry menu = app.Services.GetRequiredService<MenuRegistry>();

        menu.Register(new AdminNavItem(
            Title: "Contacts",
            Href: "/admin/contacts",
            Icon: "inbox",
            RequiredPermission: ContactsPermissions.View,
            Order: 45,
            ShowInMobileBottomNav: false));

        menu.Register(new AdminNavItem(
            Title: "About Page",
            Href: "/admin/about",
            Icon: "activity",
            RequiredPermission: AboutPermissions.View,
            Order: 48,
            ShowInMobileBottomNav: false));

        menu.Register(new AdminNavItem(
            Title: "Settings",
            Href: "/admin/settings",
            Icon: "settings",
            RequiredPermission: SettingsPermissions.View,
            Order: 50,
            ShowInMobileBottomNav: false));

        return app;
    }
}
