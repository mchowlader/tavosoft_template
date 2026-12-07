using System.ComponentModel.DataAnnotations;
using TavoSoft.Contracts.Common.Validation;

namespace TavoSoft.Contracts.Features.Roles;

public sealed class CreateRoleRequest
{
    [Required(ErrorMessage = "Role name is required.")]
    [TrimmedStringLength(2, 64, ErrorMessage = "Role name must be between 2 and 64 characters.")]
    public string Name { get; init; } = string.Empty;

    [StringLength(300, ErrorMessage = "Description cannot exceed 300 characters.")]
    public string? Description { get; init; }

    [MaxLength(200, ErrorMessage = "Cannot assign more than 200 permissions at once.")]
    public IReadOnlyList<string> PermissionCodes { get; init; } = [];
}

public sealed class UpdateRoleRequest
{
    [Required(ErrorMessage = "Role id is required.")]
    [NonEmptyGuid(ErrorMessage = "Role id is required.")]
    public Guid RoleId { get; init; }

    [Required(ErrorMessage = "Role name is required.")]
    [TrimmedStringLength(2, 64, ErrorMessage = "Role name must be between 2 and 64 characters.")]
    public string Name { get; init; } = string.Empty;

    [StringLength(300, ErrorMessage = "Description cannot exceed 300 characters.")]
    public string? Description { get; init; }
}

public sealed class SetRolePermissionsRequest
{
    [Required(ErrorMessage = "Role id is required.")]
    [NonEmptyGuid(ErrorMessage = "Role id is required.")]
    public Guid RoleId { get; init; }

    [MaxLength(200, ErrorMessage = "Cannot assign more than 200 permissions at once.")]
    public IReadOnlyList<string> PermissionCodes { get; init; } = [];
}

public sealed record RoleListItemDto(
    Guid Id,
    string Name,
    string? Description,
    bool IsSystem,
    int PermissionCount,
    int AssignedStaffCount,
    DateTimeOffset CreatedAtUtc);

public sealed record RoleDetailDto(
    Guid Id,
    string Name,
    string? Description,
    bool IsSystem,
    IReadOnlyList<string> PermissionCodes);

public sealed record PermissionItemDto(
    string Code,
    string Feature,
    string Action,
    string Description);

public sealed record PermissionGroupDto(
    string Feature,
    IReadOnlyList<PermissionItemDto> Permissions);
