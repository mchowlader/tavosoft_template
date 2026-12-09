using Microsoft.EntityFrameworkCore;
using TavoSoft.App.Common.Results;
using TavoSoft.App.Data;
using TavoSoft.Contracts.Features.About;

namespace TavoSoft.App.Features.About;

public sealed class GetAboutSectionHandler(AppDbContext dbContext)
{
    public async Task<Result<AboutSectionDetailDto>> HandleAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        if (id == Guid.Empty)
        {
            return Result.Fail<AboutSectionDetailDto>(AppError.NotFound("about.not_found", "About section not found."));
        }

        AboutSectionDetailDto? dto = await dbContext.AboutSections
            .AsNoTracking()
            .Where(x => x.Id == id)
            .Select(x => new AboutSectionDetailDto(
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
            .SingleOrDefaultAsync(cancellationToken);

        return dto is null
            ? Result.Fail<AboutSectionDetailDto>(AppError.NotFound("about.not_found", "About section not found."))
            : Result.Ok(dto);
    }
}
