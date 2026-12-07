using System.ComponentModel.DataAnnotations;
using TavoSoft.Contracts.Common;
using TavoSoft.Contracts.Common.Validation;
using TavoSoft.Contracts.Features.Categories;

namespace TavoSoft.App.ViewModels.Categories;

public sealed class CategoriesIndexViewModel
{
    public int Page { get; init; } = PagedRequest.DefaultPage;
    public int PageSize { get; init; } = PagedRequest.DefaultPageSize;
    public string? Search { get; init; }
    public bool? IsActive { get; init; }
    public string? SortBy { get; init; }
    public bool SortDesc { get; init; }
    public PagedResult<CategoryListItemDto> CategoriesPage { get; init; } =
        new([], 0, PagedRequest.DefaultPage, PagedRequest.DefaultPageSize);
    public bool CanCreate { get; init; }
    public bool CanEdit { get; init; }
    public bool CanDelete { get; init; }
}

public sealed record CategoryRowViewModel(
    CategoryListItemDto Item,
    bool CanEdit,
    bool CanDelete);

public sealed class CategoryFormViewModel
{
    public bool IsEdit { get; init; }
    public Guid CategoryId { get; init; }
    public CategoryFormInput Input { get; init; } = new();
}

public sealed class CategoryFormInput
{
    [Required(ErrorMessage = "Category name is required.")]
    [TrimmedStringLength(2, 100, ErrorMessage = "Category name must be between 2 and 100 characters.")]
    public string Name { get; set; } = string.Empty;

    [StringLength(120, ErrorMessage = "Slug cannot exceed 120 characters.")]
    [RegularExpression(@"^[a-z0-9]+(?:-[a-z0-9]+)*$", ErrorMessage = "Slug must contain lowercase letters, numbers, and hyphens only.")]
    public string? Slug { get; set; }

    [StringLength(500, ErrorMessage = "Description cannot exceed 500 characters.")]
    public string? Description { get; set; }

    [Range(0, 100000, ErrorMessage = "Display order must be between 0 and 100000.")]
    public int DisplayOrder { get; set; }

    public bool IsActive { get; set; } = true;

    public uint RowVersion { get; set; }
}
