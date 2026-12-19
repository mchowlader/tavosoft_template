using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;
using TavoSoft.App.Common.Options;
using TavoSoft.App.Data;
using TavoSoft.App.Data.Entities;
using TavoSoft.Contracts.Features.Settings;

namespace TavoSoft.App.Features.Settings;

public sealed class GetSiteSettingsHandler(
    AppDbContext dbContext,
    IMemoryCache cache,
    IOptions<AuthOptions> authOptions)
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
                s.RowVersion,
                s.AllowPublicRegistration))
            .SingleOrDefaultAsync(cancellationToken)
            ?? (SiteSettingsDto.Default with { AllowPublicRegistration = authOptions.Value.AllowPublicRegistration });

        cache.Set(CacheKey, dto, TimeSpan.FromMinutes(10));
        return dto;
    }
}
