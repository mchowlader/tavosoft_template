using TavoSoft.App.Common.Security;

namespace TavoSoft.App.Features.Audit;

public sealed class AuditPermissions : IPermissionDefinition
{
    public const string View = "audit.view";

    public static IReadOnlyList<PermissionDescriptor> GetPermissions() =>
    [
        new(View, "audit", "view", "View security and administrative audit logs")
    ];
}

public sealed class LogsPermissions : IPermissionDefinition
{
    public const string View = "logs.view";

    public static IReadOnlyList<PermissionDescriptor> GetPermissions() =>
    [
        new(View, "logs", "view", "View unhandled application error logs")
    ];
}
