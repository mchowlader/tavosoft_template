using System.ComponentModel.DataAnnotations;
using TavoSoft.Contracts.Common.Validation;

namespace TavoSoft.Contracts.Features.Staff;

public sealed class InviteStaffRequest
{
    [Required(ErrorMessage = "Full name is required.")]
    [TrimmedStringLength(2, 150, ErrorMessage = "Full name must be between 2 and 150 characters.")]
    public string FullName { get; init; } = string.Empty;

    [Required(ErrorMessage = "Email address is required.")]
    [EmailAddress(ErrorMessage = "Enter a valid email address.")]
    [StringLength(256, ErrorMessage = "Email address cannot exceed 256 characters.")]
    public string Email { get; init; } = string.Empty;

    [MaxLength(200, ErrorMessage = "Cannot assign more than 200 roles at once.")]
    public IReadOnlyList<Guid> RoleIds { get; init; } = [];
}

public sealed class AcceptStaffInviteRequest
{
    [Required(ErrorMessage = "Invite token is required.")]
    [StringLength(256, MinimumLength = 16, ErrorMessage = "Invalid invite token.")]
    public string Token { get; init; } = string.Empty;

    [Required(ErrorMessage = "Password is required.")]
    [StringLength(128, MinimumLength = 10, ErrorMessage = "Password must be at least 10 characters.")]
    public string Password { get; init; } = string.Empty;
}

public sealed class UpdateStaffRolesRequest
{
    [Required(ErrorMessage = "Staff user id is required.")]
    [NonEmptyGuid(ErrorMessage = "Staff user id is required.")]
    public Guid StaffUserId { get; init; }

    [MaxLength(200, ErrorMessage = "Cannot assign more than 200 roles at once.")]
    public IReadOnlyList<Guid> RoleIds { get; init; } = [];
}

public sealed class ToggleStaffStatusRequest
{
    [Required(ErrorMessage = "Staff user id is required.")]
    [NonEmptyGuid(ErrorMessage = "Staff user id is required.")]
    public Guid StaffUserId { get; init; }

    public bool IsActive { get; init; }
}

public sealed class ResendStaffInviteRequest
{
    [Required(ErrorMessage = "Staff user id is required.")]
    [NonEmptyGuid(ErrorMessage = "Staff user id is required.")]
    public Guid StaffUserId { get; init; }
}

public sealed class UpdateStaffRequest
{
    [Required(ErrorMessage = "Staff user id is required.")]
    [NonEmptyGuid(ErrorMessage = "Staff user id is required.")]
    public Guid StaffUserId { get; init; }

    [Required(ErrorMessage = "Full name is required.")]
    [TrimmedStringLength(2, 150, ErrorMessage = "Full name must be between 2 and 150 characters.")]
    public string FullName { get; init; } = string.Empty;

    [Phone(ErrorMessage = "Enter a valid phone number.")]
    [StringLength(30, ErrorMessage = "Phone number cannot exceed 30 characters.")]
    public string? PhoneNumber { get; init; }
}

public sealed record StaffInviteResultDto(
    Guid UserId,
    string Email,
    DateTimeOffset ExpiresAtUtc);

public sealed record StaffListItemDto(
    Guid Id,
    string FullName,
    string Email,
    bool IsActive,
    bool HasAcceptedInvite,
    DateTimeOffset CreatedAtUtc,
    IReadOnlyList<string> RoleNames);

public sealed record StaffDetailDto(
    Guid Id,
    string FullName,
    string Email,
    bool IsActive,
    bool HasAcceptedInvite,
    DateTimeOffset CreatedAtUtc,
    IReadOnlyList<Guid> RoleIds,
    IReadOnlyList<string> RoleNames,
    string? PhoneNumber = null);
