using System.ComponentModel.DataAnnotations;
using TavoSoft.Contracts.Common;
using TavoSoft.Contracts.Common.Validation;
using TavoSoft.Contracts.Features.Contacts;

namespace TavoSoft.App.ViewModels.Contacts;

public sealed class ContactFormViewModel
{
    public ContactFormInput Input { get; init; } = new();
}

public sealed class ContactFormInput
{
    [Required(ErrorMessage = "Your name is required.")]
    [TrimmedStringLength(2, 100, ErrorMessage = "Name must be between 2 and 100 characters.")]
    public string Name { get; set; } = string.Empty;

    [Required(ErrorMessage = "Email address is required.")]
    [EmailAddress(ErrorMessage = "Enter a valid email address.")]
    [StringLength(150, ErrorMessage = "Email cannot exceed 150 characters.")]
    public string Email { get; set; } = string.Empty;

    [StringLength(30, ErrorMessage = "Phone number cannot exceed 30 characters.")]
    public string? Phone { get; set; }

    [Required(ErrorMessage = "Message is required.")]
    [TrimmedStringLength(5, 2000, ErrorMessage = "Message must be between 5 and 2000 characters.")]
    public string Message { get; set; } = string.Empty;

    public string? Website { get; set; }
}

public sealed class ContactsAdminIndexViewModel
{
    public int Page { get; init; } = PagedRequest.DefaultPage;
    public int PageSize { get; init; } = PagedRequest.DefaultPageSize;
    public string? Search { get; init; }
    public PagedResult<ContactMessageListItemDto> ContactsPage { get; init; } = new([], 0, 1, PagedRequest.DefaultPageSize);
}
