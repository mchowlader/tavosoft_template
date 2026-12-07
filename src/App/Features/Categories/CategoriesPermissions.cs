using TavoSoft.App.Common.Security;

namespace TavoSoft.App.Features.Categories;

public sealed class CategoriesPermissions : IPermissionDefinition
{
    public const string View = "categories.view";
    public const string Create = "categories.create";
    public const string Edit = "categories.edit";
    public const string Delete = "categories.delete";

    public static IReadOnlyList<PermissionDescriptor> GetPermissions() =>
    [
        new(View, "categories", "view", "View categories list and details"),
        new(Create, "categories", "create", "Create new categories"),
        new(Edit, "categories", "edit", "Edit existing categories"),
        new(Delete, "categories", "delete", "Soft-delete categories")
    ];
}
