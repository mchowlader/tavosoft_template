using System.ComponentModel.DataAnnotations;
using TavoSoft.Contracts.Common.Validation;

namespace TavoSoft.Contracts.Features.Settings;

public sealed record SiteSettingsDto(
    string BusinessName,
    string Tagline,
    string WhatsAppNumber,
    string SupportEmail,
    string? Address,
    string? AboutContent,
    string? LogoPath,
    string? CopyrightText,
    uint RowVersion,
    bool AllowPublicRegistration = true)
{
    public static SiteSettingsDto Default => new(
        BusinessName: "TavoSoft",
        Tagline: "Custom Web Applications, E-Commerce, and Inventory Automation Software",
        WhatsAppNumber: "+880 1710-025023",
        SupportEmail: "contact@tavosoft.local",
        Address: "Dhaka, Bangladesh",
        AboutContent: "We build reliable, mobile-first web applications, e-commerce platforms, and inventory automation systems for growing businesses.",
        LogoPath: null,
        CopyrightText: null,
        RowVersion: 0,
        AllowPublicRegistration: true);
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

    [StringLength(2000, ErrorMessage = "About content cannot exceed 2000 characters.")]
    public string? AboutContent { get; init; }

    [StringLength(260, ErrorMessage = "Logo path cannot exceed 260 characters.")]
    public string? LogoPath { get; init; }

    [StringLength(200, ErrorMessage = "Copyright text cannot exceed 200 characters.")]
    public string? CopyrightText { get; init; }

    public bool AllowPublicRegistration { get; init; } = true;

    public uint RowVersion { get; init; }
}

public sealed class RemoveSiteLogoRequest
{
    public uint RowVersion { get; init; }
}
