using TavoSoft.App.Common.Security;

namespace TavoSoft.App.Features.Customers;

public sealed class CustomersPermissions : IPermissionDefinition
{
    public const string View = "customers.view";
    public const string Disable = "customers.disable";

    public static IReadOnlyList<PermissionDescriptor> GetPermissions() =>
    [
        new(View, "customers", "view", "View registered customers list and details"),
        new(Disable, "customers", "disable", "Disable or enable customer accounts")
    ];
}
