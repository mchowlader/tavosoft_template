namespace TavoSoft.Contracts.Common;

/// <summary>
/// Standardized paginated list response used across all Index/List pages and future APIs.
/// </summary>
public sealed record PagedResult<T>(
    IReadOnlyList<T> Items,
    int TotalCount,
    int Page,
    int PageSize)
{
    public int TotalPages => PageSize <= 0 || TotalCount <= 0
        ? 0
        : (int)Math.Ceiling(TotalCount / (double)PageSize);

    public bool HasPrevious => TotalPages > 0 && Page > 1;

    public bool HasNext => Page < TotalPages;
}
