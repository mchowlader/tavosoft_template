using System.ComponentModel.DataAnnotations;
using TavoSoft.Contracts.Common;
using TavoSoft.Contracts.Common.Validation;

namespace TavoSoft.Contracts.Features.About;

public static class AboutImageAlignment
{
    public const string Right = "Right";
    public const string Left = "Left";
}

public sealed record AboutSectionListItemDto(
    Guid Id,
    string Title,
    string? Badge,
    string Body,
    string? ImagePath,
    string ImageAlignment,
    int DisplayOrder,
    bool IsActive,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? UpdatedAtUtc,
    uint RowVersion);

public sealed record AboutSectionDetailDto(
    Guid Id,
    string Title,
    string? Badge,
    string Body,
    string? ImagePath,
    string ImageAlignment,
    int DisplayOrder,
    bool IsActive,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? UpdatedAtUtc,
    uint RowVersion);

public sealed record PublicAboutSectionDto(
    Guid Id,
    string Title,
    string? Badge,
    string Body,
    string? ImagePath,
    string ImageAlignment,
    int DisplayOrder);

public sealed class AboutSectionQueryRequest
{
    [Range(1, 100_000, ErrorMessage = "Page must be at least 1.")]
    public int Page { get; init; } = PagedRequest.DefaultPage;

    [Range(1, PagedRequest.MaxPageSize, ErrorMessage = "Page size must be between 1 and 100.")]
    public int PageSize { get; init; } = PagedRequest.DefaultPageSize;

    [StringLength(100, ErrorMessage = "Search query cannot exceed 100 characters.")]
    public string? Search { get; init; }

    public bool? IsActive { get; init; }

    public PagedRequest ToPagedRequest() => new() { Page = Page, PageSize = PageSize };
}

public sealed class CreateAboutSectionRequest
{
    [Required(ErrorMessage = "Section title is required.")]
    [TrimmedStringLength(2, 120, ErrorMessage = "Section title must be between 2 and 120 characters.")]
    public string Title { get; init; } = string.Empty;

    [StringLength(60, ErrorMessage = "Badge label cannot exceed 60 characters.")]
    public string? Badge { get; init; }

    [Required(ErrorMessage = "Section content is required.")]
    [TrimmedStringLength(10, 4000, ErrorMessage = "Section content must be between 10 and 4000 characters.")]
    public string Body { get; init; } = string.Empty;

    [StringLength(260, ErrorMessage = "Image path cannot exceed 260 characters.")]
    public string? ImagePath { get; init; }

    [Required(ErrorMessage = "Image alignment is required.")]
    [RegularExpression("^(Left|Right)$", ErrorMessage = "Image alignment must be Left or Right.")]
    public string ImageAlignment { get; init; } = AboutImageAlignment.Right;

    [Range(0, 100_000, ErrorMessage = "Display order must be between 0 and 100000.")]
    public int DisplayOrder { get; init; }

    public bool IsActive { get; init; } = true;
}

public sealed class UpdateAboutSectionRequest
{
    [NonEmptyGuid(ErrorMessage = "Valid section identifier is required.")]
    public Guid Id { get; init; }

    [Required(ErrorMessage = "Section title is required.")]
    [TrimmedStringLength(2, 120, ErrorMessage = "Section title must be between 2 and 120 characters.")]
    public string Title { get; init; } = string.Empty;

    [StringLength(60, ErrorMessage = "Badge label cannot exceed 60 characters.")]
    public string? Badge { get; init; }

    [Required(ErrorMessage = "Section content is required.")]
    [TrimmedStringLength(10, 4000, ErrorMessage = "Section content must be between 10 and 4000 characters.")]
    public string Body { get; init; } = string.Empty;

    [StringLength(260, ErrorMessage = "Image path cannot exceed 260 characters.")]
    public string? ImagePath { get; init; }

    [Required(ErrorMessage = "Image alignment is required.")]
    [RegularExpression("^(Left|Right)$", ErrorMessage = "Image alignment must be Left or Right.")]
    public string ImageAlignment { get; init; } = AboutImageAlignment.Right;

    [Range(0, 100_000, ErrorMessage = "Display order must be between 0 and 100000.")]
    public int DisplayOrder { get; init; }

    public bool IsActive { get; init; } = true;

    public bool RemoveImage { get; init; }

    public uint RowVersion { get; init; }
}

public sealed class DeleteAboutSectionRequest
{
    [NonEmptyGuid(ErrorMessage = "Valid section identifier is required.")]
    public Guid Id { get; init; }

    public uint RowVersion { get; init; }
}
