using System.ComponentModel.DataAnnotations;
using TavoSoft.Contracts.Common.Validation;

namespace TavoSoft.Contracts.Features.Customers;

public sealed class ToggleCustomerStatusRequest
{
    [Required(ErrorMessage = "Customer user id is required.")]
    [NonEmptyGuid(ErrorMessage = "Customer user id is required.")]
    public Guid CustomerUserId { get; init; }

    public bool IsActive { get; init; }
}

public sealed record CustomerListItemDto(
    Guid Id,
    string FullName,
    string Email,
    string? PhoneNumber,
    bool IsActive,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? LastLoginAtUtc);

public sealed record CustomerDetailDto(
    Guid Id,
    string FullName,
    string Email,
    string? PhoneNumber,
    bool IsActive,
    bool EmailConfirmed,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? LastLoginAtUtc,
    DateTimeOffset? LockoutEnd);
