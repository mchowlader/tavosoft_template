namespace TavoSoft.App.Common.Security;

public sealed record PermissionDescriptor(
    string Code,
    string Feature,
    string Action,
    string Description);

public sealed record PermissionGroupDescriptor(
    string Feature,
    IReadOnlyList<PermissionDescriptor> Permissions);
