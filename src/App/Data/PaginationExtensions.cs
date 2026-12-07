using Microsoft.EntityFrameworkCore;
using TavoSoft.Contracts.Common;

namespace TavoSoft.App.Data;

/// <summary>
/// Standardized DB-level pagination helper for projected IQueryable reads.
/// Always enforces MaxPageSize (100) and guards against 32-bit offset overflow.
/// </summary>
public static class PaginationExtensions
{
    public static async Task<PagedResult<TDto>> ToPagedResultAsync<TDto>(
        this IQueryable<TDto> projectedQuery,
        PagedRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(projectedQuery);
        ArgumentNullException.ThrowIfNull(request);

        int page = request.NormalizedPage;
        int pageSize = request.NormalizedPageSize;
        long offset = request.GetOffset();

        int totalCount = await projectedQuery.CountAsync(cancellationToken);

        if (totalCount == 0 || offset >= totalCount || offset > int.MaxValue)
        {
            return new PagedResult<TDto>([], totalCount, page, pageSize);
        }

        List<TDto> items = await projectedQuery
            .Skip((int)offset)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        return new PagedResult<TDto>(items, totalCount, page, pageSize);
    }
}
