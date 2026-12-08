using System.ComponentModel.DataAnnotations;
using TavoSoft.Contracts.Common;
using TavoSoft.Contracts.Common.Validation;

namespace TavoSoft.Contracts.Features.Contacts;

public sealed class SubmitContactRequest
{
    [Required(ErrorMessage = "Your name is required.")]
    [TrimmedStringLength(2, 100, ErrorMessage = "Name must be between 2 and 100 characters.")]
    public string Name { get; init; } = string.Empty;

    [Required(ErrorMessage = "Email address is required.")]
    [EmailAddress(ErrorMessage = "Enter a valid email address.")]
    [StringLength(150, ErrorMessage = "Email cannot exceed 150 characters.")]
    public string Email { get; init; } = string.Empty;

    [StringLength(30, ErrorMessage = "Phone number cannot exceed 30 characters.")]
    public string? Phone { get; init; }

    [Required(ErrorMessage = "Message is required.")]
    [TrimmedStringLength(5, 2000, ErrorMessage = "Message must be between 5 and 2000 characters.")]
    public string Message { get; init; } = string.Empty;

    public string? Website { get; init; }
}

public sealed class ContactQueryRequest
{
    [Range(1, int.MaxValue, ErrorMessage = "Page must be at least 1.")]
    public int Page { get; init; } = PagedRequest.DefaultPage;

    [Range(1, PagedRequest.MaxPageSize, ErrorMessage = "Page size must be between 1 and 100.")]
    public int PageSize { get; init; } = PagedRequest.DefaultPageSize;

    [StringLength(100, ErrorMessage = "Search query cannot exceed 100 characters.")]
    public string? Search { get; init; }
}

public sealed record ContactMessageListItemDto(
    Guid Id,
    string Name,
    string Email,
    string? Phone,
    string Message,
    string? ClientIp,
    DateTimeOffset CreatedAtUtc);
