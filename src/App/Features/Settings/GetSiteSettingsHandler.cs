using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using TavoSoft.App.Data;
using TavoSoft.App.Data.Entities;
using TavoSoft.Contracts.Features.Settings;

namespace TavoSoft.App.Features.Settings;

public sealed class GetSiteSettingsHandler(AppDbContext dbContext, IMemoryCache cache)
{
    internal const string CacheKey = "TavoSoft.SiteSettings.Current";

    public async Task<SiteSettingsDto> HandleAsync(CancellationToken cancellationToken = default)
    {
        if (cache.TryGetValue(CacheKey, out SiteSettingsDto? cached) && cached is not null)
        {
            return cached;
        }

        SiteSettingsDto dto = await dbContext.SiteSettings
            .AsNoTracking()
            .Where(s => s.Id == SiteSetting.SingletonId)
            .Select(s => new SiteSettingsDto(
                s.BusinessName,
                s.Tagline,
                s.WhatsAppNumber,
                s.SupportEmail,
                s.Address,
                s.AboutContent,
                s.LogoPath,
                s.CopyrightText,
                s.RowVersion))
            .SingleOrDefaultAsync(cancellationToken)
            ?? SiteSettingsDto.Default;

        cache.Set(CacheKey, dto, TimeSpan.FromMinutes(10));
        return dto;
    }
}
