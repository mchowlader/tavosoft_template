using Microsoft.EntityFrameworkCore;
using TavoSoft.App.Common.Results;
using TavoSoft.App.Data;
using TavoSoft.Contracts.Features.Categories;

namespace TavoSoft.App.Features.Categories;

public sealed class GetCategoryHandler(AppDbContext dbContext)
{
    public async Task<Result<CategoryDetailDto>> HandleAsync(
        Guid categoryId,
        CancellationToken cancellationToken = default)
    {
        if (categoryId == Guid.Empty)
        {
            return Result.Fail<CategoryDetailDto>(AppError.NotFound("categories.not_found", "Category not found."));
        }

        CategoryDetailDto? dto = await dbContext.Categories
            .AsNoTracking()
            .Where(c => c.Id == categoryId)
            .Select(c => new CategoryDetailDto(
                c.Id,
                c.Name,
                c.Slug,
                c.Description,
                c.DisplayOrder,
                c.IsActive,
                c.CreatedAtUtc,
                c.UpdatedAtUtc,
                c.RowVersion))
            .SingleOrDefaultAsync(cancellationToken);

        return dto is null
            ? Result.Fail<CategoryDetailDto>(AppError.NotFound("categories.not_found", "Category not found."))
            : Result.Ok(dto);
    }
}
