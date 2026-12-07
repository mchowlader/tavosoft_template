using System.ComponentModel.DataAnnotations;
using TavoSoft.Contracts.Common.Validation;

namespace TavoSoft.Contracts.Features.Auth;

public sealed class BootstrapOwnerRequest
{
    [Required(ErrorMessage = "Full name is required.")]
    [TrimmedStringLength(2, 150, ErrorMessage = "Full name must be between 2 and 150 characters.")]
    public string FullName { get; init; } = string.Empty;

    [Required(ErrorMessage = "Email address is required.")]
    [EmailAddress(ErrorMessage = "Enter a valid email address.")]
    [StringLength(256, ErrorMessage = "Email address cannot exceed 256 characters.")]
    public string Email { get; init; } = string.Empty;

    [Required(ErrorMessage = "Password is required.")]
    [StringLength(128, MinimumLength = 10, ErrorMessage = "Password must be at least 10 characters.")]
    public string Password { get; init; } = string.Empty;
}

public sealed class LoginRequest
{
    [Required(ErrorMessage = "Email address is required.")]
    [EmailAddress(ErrorMessage = "Enter a valid email address.")]
    [StringLength(256, ErrorMessage = "Email address cannot exceed 256 characters.")]
    public string Email { get; init; } = string.Empty;

    [Required(ErrorMessage = "Password is required.")]
    [StringLength(128, MinimumLength = 1, ErrorMessage = "Password is required.")]
    public string Password { get; init; } = string.Empty;

    public bool RememberMe { get; init; }
}

public sealed class RegisterVisitorRequest
{
    [Required(ErrorMessage = "Full name is required.")]
    [TrimmedStringLength(2, 150, ErrorMessage = "Full name must be between 2 and 150 characters.")]
    public string FullName { get; init; } = string.Empty;

    [Required(ErrorMessage = "Email address is required.")]
    [EmailAddress(ErrorMessage = "Enter a valid email address.")]
    [StringLength(256, ErrorMessage = "Email address cannot exceed 256 characters.")]
    public string Email { get; init; } = string.Empty;

    [Phone(ErrorMessage = "Enter a valid phone number.")]
    [StringLength(30, ErrorMessage = "Phone number cannot exceed 30 characters.")]
    public string? PhoneNumber { get; init; }

    [Required(ErrorMessage = "Password is required.")]
    [StringLength(128, MinimumLength = 10, ErrorMessage = "Password must be at least 10 characters.")]
    public string Password { get; init; } = string.Empty;
}

public sealed class ChangePasswordRequest
{
    [Required(ErrorMessage = "Current password is required.")]
    [StringLength(128, MinimumLength = 1, ErrorMessage = "Current password is required.")]
    public string CurrentPassword { get; init; } = string.Empty;

    [Required(ErrorMessage = "New password is required.")]
    [StringLength(128, MinimumLength = 10, ErrorMessage = "New password must be at least 10 characters.")]
    public string NewPassword { get; init; } = string.Empty;
}

public sealed class ForgotPasswordRequest
{
    [Required(ErrorMessage = "Email address is required.")]
    [EmailAddress(ErrorMessage = "Enter a valid email address.")]
    [StringLength(256, ErrorMessage = "Email address cannot exceed 256 characters.")]
    public string Email { get; init; } = string.Empty;
}

public sealed class ResetPasswordRequest
{
    [Required(ErrorMessage = "Reset token is required.")]
    [StringLength(256, MinimumLength = 16, ErrorMessage = "Invalid reset token.")]
    public string Token { get; init; } = string.Empty;

    [Required(ErrorMessage = "New password is required.")]
    [StringLength(128, MinimumLength = 10, ErrorMessage = "New password must be at least 10 characters.")]
    public string NewPassword { get; init; } = string.Empty;
}

public sealed record AuthenticatedUserDto(
    Guid UserId,
    string FullName,
    string Email,
    string UserType,
    IReadOnlyList<string> Permissions);

public sealed record OwnerBootstrapStatusDto(bool IsBootstrapped);

public sealed record UserProfileDto(
    Guid UserId,
    string FullName,
    string Email,
    string? PhoneNumber,
    string UserType,
    DateTimeOffset CreatedAtUtc);

public sealed class UpdateProfileRequest
{
    [Required(ErrorMessage = "Full name is required.")]
    [TrimmedStringLength(2, 150, ErrorMessage = "Full name must be between 2 and 150 characters.")]
    public string FullName { get; init; } = string.Empty;

    [Phone(ErrorMessage = "Enter a valid phone number.")]
    [StringLength(30, ErrorMessage = "Phone number cannot exceed 30 characters.")]
    public string? PhoneNumber { get; init; }
}
