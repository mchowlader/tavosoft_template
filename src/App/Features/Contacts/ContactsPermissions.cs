using TavoSoft.App.Common.Security;

namespace TavoSoft.App.Features.Contacts;

public sealed class ContactsPermissions : IPermissionDefinition
{
    public const string View = "contacts.view";

    public static IReadOnlyList<PermissionDescriptor> GetPermissions() =>
    [
        new(View, "contacts", "view", "View incoming contact form messages")
    ];
}
