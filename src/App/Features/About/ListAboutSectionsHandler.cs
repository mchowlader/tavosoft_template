using Microsoft.EntityFrameworkCore;
using TavoSoft.App.Common.Results;
using TavoSoft.App.Data;
using TavoSoft.App.Data.Entities;
using TavoSoft.Contracts.Common;
using TavoSoft.Contracts.Common.Validation;
using TavoSoft.Contracts.Features.About;

namespace TavoSoft.App.Features.About;

public sealed class ListAboutSectionsHandler(AppDbContext dbContext)
{
    public async Task<Result<PagedResult<AboutSectionListItemDto>>> HandleAsync(
        AboutSectionQueryRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        IReadOnlyDictionary<string, string[]> errors = DtoValidator.Validate(request);
        if (errors.Count > 0)
        {
            return Result.Fail<PagedResult<AboutSectionListItemDto>>(AppError.Validation(errors));
        }

        IQueryable<AboutSection> query = dbContext.AboutSections.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(request.Search))
        {
            string pattern = $"%{SqlLikeHelper.EscapeLikePattern(request.Search.Trim())}%";
            query = query.Where(x =>
                EF.Functions.ILike(x.Title, pattern, "\\")
                || (x.Badge != null && EF.Functions.ILike(x.Badge, pattern, "\\"))
                || EF.Functions.ILike(x.Body, pattern, "\\"));
        }

        if (request.IsActive.HasValue)
        {
            query = query.Where(x => x.IsActive == request.IsActive.Value);
        }

        PagedResult<AboutSectionListItemDto> page = await query
            .OrderBy(x => x.DisplayOrder)
            .ThenBy(x => x.CreatedAtUtc)
            .ThenBy(x => x.Id)
            .Select(x => new AboutSectionListItemDto(
                x.Id,
                x.Title,
                x.Badge,
                x.Body,
                x.ImagePath,
                x.ImageAlignment,
                x.DisplayOrder,
                x.IsActive,
                x.CreatedAtUtc,
                x.UpdatedAtUtc,
                x.RowVersion))
            .ToPagedResultAsync(request.ToPagedRequest(), cancellationToken);

        return Result.Ok(page);
    }
}
