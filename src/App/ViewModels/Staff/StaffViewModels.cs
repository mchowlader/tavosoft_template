using System.ComponentModel.DataAnnotations;
using TavoSoft.Contracts.Common;
using TavoSoft.Contracts.Common.Validation;
using TavoSoft.Contracts.Features.Roles;
using TavoSoft.Contracts.Features.Staff;

namespace TavoSoft.App.ViewModels.Staff;

public sealed class StaffIndexViewModel
{
    public int Page { get; init; } = PagedRequest.DefaultPage;
    public int PageSize { get; init; } = PagedRequest.DefaultPageSize;
    public string? Search { get; init; }
    public string? SortBy { get; init; }
    public bool SortDesc { get; init; }
    public PagedResult<StaffListItemDto> StaffPage { get; init; } =
        new([], 0, PagedRequest.DefaultPage, PagedRequest.DefaultPageSize);
    public bool CanCreate { get; init; }
    public bool CanEdit { get; init; }
    public bool CanAssignRoles { get; init; }
    public bool CanToggleStatus { get; init; }
}

public sealed class StaffInviteViewModel
{
    public InviteInput Input { get; init; } = new();
    public IReadOnlyList<RoleListItemDto> AvailableRoles { get; init; } = [];
    public bool CanAssignRoles { get; init; }
}

public sealed class InviteInput
{
    [Required(ErrorMessage = "Full name is required.")]
    [TrimmedStringLength(2, 150, ErrorMessage = "Full name must be between 2 and 150 characters.")]
    public string FullName { get; set; } = string.Empty;

    [Required(ErrorMessage = "Email address is required.")]
    [EmailAddress(ErrorMessage = "Enter a valid email address.")]
    [StringLength(256, ErrorMessage = "Email address cannot exceed 256 characters.")]
    public string Email { get; set; } = string.Empty;

    public List<Guid> RoleIds { get; set; } = [];
}

public sealed class StaffAssignRolesViewModel
{
    public StaffDetailDto? Staff { get; init; }
    public IReadOnlyList<RoleListItemDto> AllRoles { get; init; } = [];
    public List<Guid> SelectedRoleIds { get; init; } = [];
}

public sealed class StaffEditViewModel
{
    public StaffDetailDto? Staff { get; init; }
    public StaffEditInput Input { get; init; } = new();
}

public sealed class StaffEditInput
{
    [Required(ErrorMessage = "Full name is required.")]
    [TrimmedStringLength(2, 150, ErrorMessage = "Full name must be between 2 and 150 characters.")]
    public string FullName { get; set; } = string.Empty;

    [Phone(ErrorMessage = "Enter a valid phone number.")]
    [StringLength(30, ErrorMessage = "Phone number cannot exceed 30 characters.")]
    public string? PhoneNumber { get; set; }
}

public sealed class AcceptInviteViewModel
{
    public AcceptInviteInput Input { get; init; } = new();
}

public sealed class AcceptInviteInput
{
    [Required(ErrorMessage = "Invite token is required.")]
    [StringLength(256, MinimumLength = 16, ErrorMessage = "Invalid invite token.")]
    public string Token { get; set; } = string.Empty;

    [Required(ErrorMessage = "Password is required.")]
    [StringLength(128, MinimumLength = 10, ErrorMessage = "Password must be at least 10 characters.")]
    public string Password { get; set; } = string.Empty;

    [Required(ErrorMessage = "Please confirm your password.")]
    [Compare(nameof(Password), ErrorMessage = "Passwords do not match.")]
    public string ConfirmPassword { get; set; } = string.Empty;
}
