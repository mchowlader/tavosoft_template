using System.ComponentModel.DataAnnotations;
using TavoSoft.Contracts.Common;
using TavoSoft.Contracts.Common.Validation;
using TavoSoft.Contracts.Features.About;
using TavoSoft.Contracts.Features.Settings;

namespace TavoSoft.App.ViewModels.About;

public sealed record AboutPageViewModel(
    SiteSettingsDto Site,
    IReadOnlyList<PublicAboutSectionDto> Sections);

public sealed class AboutAdminIndexViewModel
{
    public int Page { get; init; }
    public int PageSize { get; init; }
    public string? Search { get; init; }
    public PagedResult<AboutSectionListItemDto> SectionsPage { get; init; } = new([], 0, 1, PagedRequest.DefaultPageSize);
    public bool CanCreate { get; init; }
    public bool CanEdit { get; init; }
    public bool CanDelete { get; init; }
}

public sealed class AboutSectionFormViewModel
{
    public bool IsEdit { get; init; }
    public Guid? SectionId { get; init; }
    public string? CurrentImagePath { get; init; }
    public AboutSectionFormInput Input { get; init; } = new();
}

public sealed class AboutSectionFormInput
{
    [Required(ErrorMessage = "Section title is required.")]
    [TrimmedStringLength(2, 120, ErrorMessage = "Section title must be between 2 and 120 characters.")]
    public string Title { get; set; } = string.Empty;

    [StringLength(60, ErrorMessage = "Badge label cannot exceed 60 characters.")]
    public string? Badge { get; set; }

    [Required(ErrorMessage = "Section content is required.")]
    [TrimmedStringLength(10, 4000, ErrorMessage = "Section content must be between 10 and 4000 characters.")]
    public string Body { get; set; } = string.Empty;

    [Required(ErrorMessage = "Image alignment is required.")]
    [RegularExpression("^(Left|Right)$", ErrorMessage = "Image alignment must be Left or Right.")]
    public string ImageAlignment { get; set; } = AboutImageAlignment.Right;

    [Range(0, 100_000, ErrorMessage = "Display order must be between 0 and 100000.")]
    public int DisplayOrder { get; set; }

    public bool IsActive { get; set; } = true;

    public bool RemoveImage { get; set; }

    public IFormFile? ImageFile { get; set; }

    public uint RowVersion { get; set; }
}
