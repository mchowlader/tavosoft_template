using System.ComponentModel.DataAnnotations;
using TavoSoft.Contracts.Common;
using TavoSoft.Contracts.Common.Validation;

namespace TavoSoft.Contracts.Features.Categories;

public sealed class CategoryQueryRequest
{
    [Range(1, int.MaxValue, ErrorMessage = "Page must be at least 1.")]
    public int Page { get; init; } = PagedRequest.DefaultPage;

    [Range(1, PagedRequest.MaxPageSize, ErrorMessage = "Page size must be between 1 and 100.")]
    public int PageSize { get; init; } = PagedRequest.DefaultPageSize;

    [StringLength(100, ErrorMessage = "Search query cannot exceed 100 characters.")]
    public string? Search { get; init; }

    public bool? IsActive { get; init; }

    [StringLength(32, ErrorMessage = "Sort field is invalid.")]
    public string? SortBy { get; init; }

    public bool SortDesc { get; init; }

    public PagedRequest ToPagedRequest() => new()
    {
        Page = Page,
        PageSize = PageSize,
        Search = Search,
        SortBy = SortBy,
        SortDesc = SortDesc
    };
}

public sealed record CategoryListItemDto(
    Guid Id,
    string Name,
    string Slug,
    string? Description,
    int DisplayOrder,
    bool IsActive,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? UpdatedAtUtc,
    uint RowVersion);

public sealed record CategoryDetailDto(
    Guid Id,
    string Name,
    string Slug,
    string? Description,
    int DisplayOrder,
    bool IsActive,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? UpdatedAtUtc,
    uint RowVersion);

public sealed class CreateCategoryRequest
{
    [Required(ErrorMessage = "Category name is required.")]
    [TrimmedStringLength(2, 100, ErrorMessage = "Category name must be between 2 and 100 characters.")]
    public string Name { get; init; } = string.Empty;

    [StringLength(120, ErrorMessage = "Slug cannot exceed 120 characters.")]
    [RegularExpression(@"^[a-z0-9]+(?:-[a-z0-9]+)*$", ErrorMessage = "Slug must contain lowercase letters, numbers, and hyphens only.")]
    public string? Slug { get; init; }

    [StringLength(500, ErrorMessage = "Description cannot exceed 500 characters.")]
    public string? Description { get; init; }

    [Range(0, 100000, ErrorMessage = "Display order must be between 0 and 100000.")]
    public int DisplayOrder { get; init; }

    public bool IsActive { get; init; } = true;
}

public sealed class UpdateCategoryRequest
{
    [NonEmptyGuid(ErrorMessage = "Category ID is required.")]
    public Guid Id { get; init; }

    [Required(ErrorMessage = "Category name is required.")]
    [TrimmedStringLength(2, 100, ErrorMessage = "Category name must be between 2 and 100 characters.")]
    public string Name { get; init; } = string.Empty;

    [StringLength(120, ErrorMessage = "Slug cannot exceed 120 characters.")]
    [RegularExpression(@"^[a-z0-9]+(?:-[a-z0-9]+)*$", ErrorMessage = "Slug must contain lowercase letters, numbers, and hyphens only.")]
    public string? Slug { get; init; }

    [StringLength(500, ErrorMessage = "Description cannot exceed 500 characters.")]
    public string? Description { get; init; }

    [Range(0, 100000, ErrorMessage = "Display order must be between 0 and 100000.")]
    public int DisplayOrder { get; init; }

    public bool IsActive { get; init; } = true;

    public uint RowVersion { get; init; }
}

public sealed class DeleteCategoryRequest
{
    [NonEmptyGuid(ErrorMessage = "Category ID is required.")]
    public Guid Id { get; init; }

    public uint RowVersion { get; init; }
}
