using System.ComponentModel.DataAnnotations;
using TavoSoft.Contracts.Common;
using TavoSoft.Contracts.Common.Validation;
using TavoSoft.Contracts.Features.Roles;

namespace TavoSoft.App.ViewModels.Roles;

public sealed class RolesIndexViewModel
{
    public int Page { get; init; } = PagedRequest.DefaultPage;
    public int PageSize { get; init; } = PagedRequest.DefaultPageSize;
    public string? Search { get; init; }
    public PagedResult<RoleListItemDto> RolesPage { get; init; } =
        new([], 0, PagedRequest.DefaultPage, PagedRequest.DefaultPageSize);
    public bool CanCreate { get; init; }
    public bool CanEdit { get; init; }
    public bool CanDelete { get; init; }
}

public sealed class RoleCreateViewModel
{
    public RoleFormInput Input { get; init; } = new();
    public IReadOnlyList<PermissionGroupDto> PermissionGroups { get; init; } = [];
}

public sealed class RoleEditViewModel
{
    public RoleDetailDto? Role { get; init; }
    public IReadOnlyList<PermissionGroupDto> PermissionGroups { get; init; } = [];
    public RoleFormInput Input { get; init; } = new();
    public bool IsReadOnly { get; init; }
}

public sealed class RoleFormInput
{
    [Required(ErrorMessage = "Role name is required.")]
    [TrimmedStringLength(2, 64, ErrorMessage = "Role name must be between 2 and 64 characters.")]
    public string Name { get; set; } = string.Empty;

    [StringLength(300, ErrorMessage = "Description cannot exceed 300 characters.")]
    public string? Description { get; set; }

    public List<string> PermissionCodes { get; set; } = [];
}

public sealed record PermissionMatrixViewModel(
    IReadOnlyList<PermissionGroupDto> PermissionGroups,
    IReadOnlyList<string> SelectedCodes,
    bool IsReadOnly);
