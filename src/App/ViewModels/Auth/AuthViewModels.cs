using System.ComponentModel.DataAnnotations;
using TavoSoft.Contracts.Common.Validation;

namespace TavoSoft.App.ViewModels.Auth;

public sealed class LandingViewModel
{
    public bool IsBootstrapped { get; init; } = true;
}

public sealed class SetupViewModel
{
    public SetupInput Input { get; init; } = new();
}

public sealed class SetupInput
{
    [Required(ErrorMessage = "Full name is required.")]
    [TrimmedStringLength(2, 150, ErrorMessage = "Full name must be between 2 and 150 characters.")]
    public string FullName { get; set; } = string.Empty;

    [Required(ErrorMessage = "Email address is required.")]
    [EmailAddress(ErrorMessage = "Enter a valid email address.")]
    [StringLength(256, ErrorMessage = "Email address cannot exceed 256 characters.")]
    public string Email { get; set; } = string.Empty;

    [Required(ErrorMessage = "Password is required.")]
    [StringLength(128, MinimumLength = 10, ErrorMessage = "Password must be at least 10 characters.")]
    public string Password { get; set; } = string.Empty;

    [Required(ErrorMessage = "Please confirm your password.")]
    [Compare(nameof(Password), ErrorMessage = "Passwords do not match.")]
    public string ConfirmPassword { get; set; } = string.Empty;
}

public sealed class RegisterViewModel
{
    public RegisterInput Input { get; init; } = new();
}

public sealed class RegisterInput
{
    [Required(ErrorMessage = "Full name is required.")]
    [TrimmedStringLength(2, 150, ErrorMessage = "Full name must be between 2 and 150 characters.")]
    public string FullName { get; set; } = string.Empty;

    [Required(ErrorMessage = "Email address is required.")]
    [EmailAddress(ErrorMessage = "Enter a valid email address.")]
    [StringLength(256, ErrorMessage = "Email address cannot exceed 256 characters.")]
    public string Email { get; set; } = string.Empty;

    [Phone(ErrorMessage = "Enter a valid phone number.")]
    [StringLength(30, ErrorMessage = "Phone number cannot exceed 30 characters.")]
    public string? PhoneNumber { get; set; }

    [Required(ErrorMessage = "Password is required.")]
    [StringLength(128, MinimumLength = 10, ErrorMessage = "Password must be at least 10 characters.")]
    public string Password { get; set; } = string.Empty;

    [Required(ErrorMessage = "Please confirm your password.")]
    [Compare(nameof(Password), ErrorMessage = "Passwords do not match.")]
    public string ConfirmPassword { get; set; } = string.Empty;
}

public sealed class LoginViewModel
{
    public LoginInput Input { get; init; } = new();
    public string? ReturnUrl { get; init; }
}

public sealed class LoginInput
{
    [Required(ErrorMessage = "Email address is required.")]
    [EmailAddress(ErrorMessage = "Enter a valid email address.")]
    [StringLength(256, ErrorMessage = "Email address cannot exceed 256 characters.")]
    public string Email { get; set; } = string.Empty;

    [Required(ErrorMessage = "Password is required.")]
    [StringLength(128, MinimumLength = 1, ErrorMessage = "Password is required.")]
    public string Password { get; set; } = string.Empty;

    public bool RememberMe { get; set; }
}

public sealed class ForgotPasswordViewModel
{
    public ForgotPasswordInput Input { get; init; } = new();
    public bool RequestSubmitted { get; init; }
}

public sealed class ForgotPasswordInput
{
    [Required(ErrorMessage = "Email address is required.")]
    [EmailAddress(ErrorMessage = "Enter a valid email address.")]
    [StringLength(256, ErrorMessage = "Email address cannot exceed 256 characters.")]
    public string Email { get; set; } = string.Empty;
}

public sealed class ResetPasswordViewModel
{
    public ResetPasswordInput Input { get; init; } = new();
}

public sealed class ResetPasswordInput
{
    [Required(ErrorMessage = "Reset token is required.")]
    [StringLength(256, MinimumLength = 16, ErrorMessage = "Invalid reset token.")]
    public string Token { get; set; } = string.Empty;

    [Required(ErrorMessage = "New password is required.")]
    [StringLength(128, MinimumLength = 10, ErrorMessage = "New password must be at least 10 characters.")]
    public string NewPassword { get; set; } = string.Empty;

    [Required(ErrorMessage = "Please confirm your new password.")]
    [Compare(nameof(NewPassword), ErrorMessage = "Passwords do not match.")]
    public string ConfirmPassword { get; set; } = string.Empty;
}
