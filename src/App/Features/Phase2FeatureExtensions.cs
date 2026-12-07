using TavoSoft.App.Features.Audit;
using TavoSoft.App.Features.Auth;
using TavoSoft.App.Features.Roles;
using TavoSoft.App.Features.Staff;

namespace TavoSoft.App.Features;

public static class Phase2FeatureExtensions
{
    public static IServiceCollection AddPhase2Features(this IServiceCollection services)
    {
        // Audit
        services.AddScoped<IAuditWriter, AuditWriter>();
        services.AddScoped<ListAuditLogsHandler>();

        // Auth & Onboarding
        services.AddScoped<BootstrapOwnerHandler>();
        services.AddScoped<AuthenticateUserHandler>();
        services.AddScoped<RegisterVisitorHandler>();
        services.AddScoped<ChangePasswordHandler>();
        services.AddScoped<ForgotPasswordHandler>();
        services.AddScoped<ResetPasswordHandler>();

        // Staff
        services.AddScoped<InviteStaffHandler>();
        services.AddScoped<ResendStaffInviteHandler>();
        services.AddScoped<UpdateStaffHandler>();
        services.AddScoped<AcceptStaffInviteHandler>();
        services.AddScoped<ListStaffHandler>();
        services.AddScoped<ToggleStaffStatusHandler>();
        services.AddScoped<UpdateStaffRolesHandler>();

        // Roles & Permissions
        services.AddScoped<ListRolesHandler>();
        services.AddScoped<ListPermissionGroupsHandler>();
        services.AddScoped<CreateRoleHandler>();
        services.AddScoped<UpdateRoleHandler>();
        services.AddScoped<DeleteRoleHandler>();
        services.AddScoped<SetRolePermissionsHandler>();

        return services;
    }
}
