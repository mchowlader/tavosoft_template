using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using TavoSoft.App.Data;
using TavoSoft.Contracts.Features.About;

namespace TavoSoft.App.Features.About;

public sealed class ListPublicAboutSectionsHandler(AppDbContext dbContext, IMemoryCache cache)
{
    internal const string CacheKey = "TavoSoft.AboutSections.Public";

    public async Task<IReadOnlyList<PublicAboutSectionDto>> HandleAsync(CancellationToken cancellationToken = default)
    {
        if (cache.TryGetValue(CacheKey, out IReadOnlyList<PublicAboutSectionDto>? cached) && cached is not null)
        {
            return cached;
        }

        PublicAboutSectionDto[] sections = await dbContext.AboutSections
            .AsNoTracking()
            .Where(x => x.IsActive)
            .OrderBy(x => x.DisplayOrder)
            .ThenBy(x => x.CreatedAtUtc)
            .ThenBy(x => x.Id)
            .Take(50)
            .Select(x => new PublicAboutSectionDto(
                x.Id,
                x.Title,
                x.Badge,
                x.Body,
                x.ImagePath,
                x.ImageAlignment,
                x.DisplayOrder))
            .ToArrayAsync(cancellationToken);

        cache.Set(CacheKey, (IReadOnlyList<PublicAboutSectionDto>)sections, TimeSpan.FromMinutes(10));
        return sections;
    }
}
