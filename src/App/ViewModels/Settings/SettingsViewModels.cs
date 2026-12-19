using System.ComponentModel.DataAnnotations;
using TavoSoft.Contracts.Common.Validation;

namespace TavoSoft.App.ViewModels.Settings;

public sealed class SiteSettingsViewModel
{
    public bool CanEdit { get; init; }
    public SiteSettingsInput Input { get; init; } = new();
}

public sealed class SiteSettingsInput
{
    [Required(ErrorMessage = "Business name is required.")]
    [TrimmedStringLength(2, 100, ErrorMessage = "Business name must be between 2 and 100 characters.")]
    public string BusinessName { get; set; } = string.Empty;

    [Required(ErrorMessage = "Tagline is required.")]
    [TrimmedStringLength(4, 200, ErrorMessage = "Tagline must be between 4 and 200 characters.")]
    public string Tagline { get; set; } = string.Empty;

    [Required(ErrorMessage = "WhatsApp number is required.")]
    [TrimmedStringLength(6, 30, ErrorMessage = "WhatsApp number must be between 6 and 30 characters.")]
    public string WhatsAppNumber { get; set; } = string.Empty;

    [Required(ErrorMessage = "Support email is required.")]
    [EmailAddress(ErrorMessage = "Enter a valid email address.")]
    [StringLength(150, ErrorMessage = "Email cannot exceed 150 characters.")]
    public string SupportEmail { get; set; } = string.Empty;

    [StringLength(250, ErrorMessage = "Address cannot exceed 250 characters.")]
    public string? Address { get; set; }

    [StringLength(2000, ErrorMessage = "About content cannot exceed 2000 characters.")]
    public string? AboutContent { get; set; }

    [StringLength(200, ErrorMessage = "Copyright text cannot exceed 200 characters.")]
    public string? CopyrightText { get; set; }

    public bool AllowPublicRegistration { get; set; } = true;

    public string? LogoPath { get; set; }
    public IFormFile? LogoFile { get; set; }

    public uint RowVersion { get; set; }
}
