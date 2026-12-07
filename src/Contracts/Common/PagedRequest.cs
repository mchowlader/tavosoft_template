using System.ComponentModel.DataAnnotations;

namespace TavoSoft.Contracts.Common;

/// <summary>
/// Shared pagination and filtering contract used by both UI and Handlers.
/// </summary>
public sealed class PagedRequest
{
    public const int DefaultPage = 1;
    public const int DefaultPageSize = 20;
    public const int MaxPageSize = 100;

    [Range(1, int.MaxValue, ErrorMessage = "Page must be at least 1.")]
    public int Page { get; init; } = DefaultPage;

    [Range(1, MaxPageSize, ErrorMessage = "Page size must be between 1 and 100.")]
    public int PageSize { get; init; } = DefaultPageSize;

    [StringLength(100, ErrorMessage = "Search query cannot exceed 100 characters.")]
    public string? Search { get; init; }

    [StringLength(50, ErrorMessage = "Sort field cannot exceed 50 characters.")]
    public string? SortBy { get; init; }

    public bool SortDesc { get; init; }

    public int NormalizedPage => Page < 1 ? DefaultPage : Page;

    public int NormalizedPageSize => PageSize switch
    {
        < 1 => DefaultPageSize,
        > MaxPageSize => MaxPageSize,
        _ => PageSize
    };

    /// <summary>
    /// Computes zero-based row offset using 64-bit arithmetic to prevent integer overflow.
    /// </summary>
    public long GetOffset() => ((long)NormalizedPage - 1L) * NormalizedPageSize;
}
