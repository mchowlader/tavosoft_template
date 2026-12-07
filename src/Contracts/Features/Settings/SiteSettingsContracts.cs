using System.ComponentModel.DataAnnotations;
using TavoSoft.Contracts.Common.Validation;

namespace TavoSoft.Contracts.Features.Settings;

public sealed record SiteSettingsDto(
    string BusinessName,
    string Tagline,
    string WhatsAppNumber,
    string SupportEmail,
    string? Address,
    string CopyrightText,
    uint RowVersion)
{
    public static SiteSettingsDto Default => new(
        BusinessName: "TavoSoft",
        Tagline: "Custom Web Applications, E-Commerce, and Inventory Automation Software",
        WhatsAppNumber: "+880 1710-025023",
        SupportEmail: "contact@tavosoft.local",
        Address: "Dhaka, Bangladesh",
        CopyrightText: "TavoSoft",
        RowVersion: 0);
}

public sealed class UpdateSiteSettingsRequest
{
    [Required(ErrorMessage = "Business name is required.")]
    [TrimmedStringLength(2, 100, ErrorMessage = "Business name must be between 2 and 100 characters.")]
    public string BusinessName { get; init; } = string.Empty;

    [Required(ErrorMessage = "Tagline is required.")]
    [TrimmedStringLength(4, 200, ErrorMessage = "Tagline must be between 4 and 200 characters.")]
    public string Tagline { get; init; } = string.Empty;

    [Required(ErrorMessage = "WhatsApp number is required.")]
    [TrimmedStringLength(6, 30, ErrorMessage = "WhatsApp number must be between 6 and 30 characters.")]
    public string WhatsAppNumber { get; init; } = string.Empty;

    [Required(ErrorMessage = "Support email is required.")]
    [EmailAddress(ErrorMessage = "Enter a valid email address.")]
    [StringLength(150, ErrorMessage = "Email cannot exceed 150 characters.")]
    public string SupportEmail { get; init; } = string.Empty;

    [StringLength(250, ErrorMessage = "Address cannot exceed 250 characters.")]
    public string? Address { get; init; }

    [Required(ErrorMessage = "Copyright text is required.")]
    [TrimmedStringLength(2, 120, ErrorMessage = "Copyright text must be between 2 and 120 characters.")]
    public string CopyrightText { get; init; } = string.Empty;

    public uint RowVersion { get; init; }
}
