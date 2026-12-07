using System.ComponentModel.DataAnnotations;
using TavoSoft.Contracts.Common.Validation;
using TavoSoft.Contracts.Features.Auth;

namespace TavoSoft.App.ViewModels.Account;

public sealed class AccountProfileViewModel
{
    public UserProfileDto? Profile { get; init; }
    public string? ProfileSummaryError { get; init; }
    public string? PasswordSummaryError { get; init; }
    public ProfileInput ProfileForm { get; init; } = new();
    public PasswordInput PasswordForm { get; init; } = new();
}

public sealed class ProfileInput
{
    [Required(ErrorMessage = "Full name is required.")]
    [TrimmedStringLength(2, 150, ErrorMessage = "Full name must be between 2 and 150 characters.")]
    public string FullName { get; set; } = string.Empty;

    [Phone(ErrorMessage = "Enter a valid phone number.")]
    [StringLength(30, ErrorMessage = "Phone number cannot exceed 30 characters.")]
    public string? PhoneNumber { get; set; }
}

public sealed class PasswordInput
{
    [Required(ErrorMessage = "Current password is required.")]
    [StringLength(128, MinimumLength = 1, ErrorMessage = "Current password is required.")]
    public string CurrentPassword { get; set; } = string.Empty;

    [Required(ErrorMessage = "New password is required.")]
    [StringLength(128, MinimumLength = 10, ErrorMessage = "New password must be at least 10 characters.")]
    public string NewPassword { get; set; } = string.Empty;

    [Required(ErrorMessage = "Please confirm your new password.")]
    [Compare(nameof(NewPassword), ErrorMessage = "Passwords do not match.")]
    public string ConfirmNewPassword { get; set; } = string.Empty;
}
