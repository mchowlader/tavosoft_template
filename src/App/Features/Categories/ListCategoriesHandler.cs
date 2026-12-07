using Microsoft.EntityFrameworkCore;
using TavoSoft.App.Common.Results;
using TavoSoft.App.Data;
using TavoSoft.App.Data.Entities;
using TavoSoft.Contracts.Common;
using TavoSoft.Contracts.Common.Validation;
using TavoSoft.Contracts.Features.Categories;

namespace TavoSoft.App.Features.Categories;

public sealed class ListCategoriesHandler(AppDbContext dbContext)
{
    public async Task<Result<PagedResult<CategoryListItemDto>>> HandleAsync(
        CategoryQueryRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        IReadOnlyDictionary<string, string[]> errors = DtoValidator.Validate(request);
        if (errors.Count > 0)
        {
            return Result.Fail<PagedResult<CategoryListItemDto>>(AppError.Validation(errors));
        }

        IQueryable<Category> query = dbContext.Categories.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(request.Search))
        {
            string pattern = $"%{SqlLikeHelper.EscapeLikePattern(request.Search.Trim())}%";
            query = query.Where(c =>
                EF.Functions.ILike(c.Name, pattern, "\\")
                || EF.Functions.ILike(c.Slug, pattern, "\\")
                || (c.Description != null && EF.Functions.ILike(c.Description, pattern, "\\")));
        }

        if (request.IsActive.HasValue)
        {
            query = query.Where(c => c.IsActive == request.IsActive.Value);
        }

        string sortKey = (request.SortBy ?? string.Empty).Trim().ToUpperInvariant();
        query = (sortKey, request.SortDesc) switch
        {
            ("NAME", true) => query.OrderByDescending(c => c.Name).ThenBy(c => c.Id),
            ("NAME", false) => query.OrderBy(c => c.Name).ThenBy(c => c.Id),
            ("CREATEDASC", _) => query.OrderBy(c => c.CreatedAtUtc).ThenBy(c => c.Id),
            ("CREATED", _) => query.OrderByDescending(c => c.CreatedAtUtc).ThenByDescending(c => c.Id),
            (_, true) => query.OrderByDescending(c => c.DisplayOrder).ThenBy(c => c.Name).ThenBy(c => c.Id),
            _ => query.OrderBy(c => c.DisplayOrder).ThenBy(c => c.Name).ThenBy(c => c.Id)
        };

        PagedResult<CategoryListItemDto> page = await query
            .Select(c => new CategoryListItemDto(
                c.Id,
                c.Name,
                c.Slug,
                c.Description,
                c.DisplayOrder,
                c.IsActive,
                c.CreatedAtUtc,
                c.UpdatedAtUtc,
                c.RowVersion))
            .ToPagedResultAsync(request.ToPagedRequest(), cancellationToken);

        return Result.Ok(page);
    }
}
