using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using TavoSoft.App.Common.Results;
using TavoSoft.App.Data;
using TavoSoft.App.Data.Entities;
using TavoSoft.App.Features.Audit;
using TavoSoft.Contracts.Common.Validation;
using TavoSoft.Contracts.Features.Settings;

namespace TavoSoft.App.Features.Settings;

public sealed class RemoveSiteLogoHandler(
    AppDbContext dbContext,
    IMemoryCache cache,
    IAuditWriter auditWriter)
{
    public async Task<Result<string?>> HandleAsync(
        RemoveSiteLogoRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        IReadOnlyDictionary<string, string[]> errors = DtoValidator.Validate(request);
        if (errors.Count > 0)
        {
            return Result.Fail<string?>(AppError.Validation(errors));
        }

        SiteSetting? entity = await dbContext.SiteSettings
            .SingleOrDefaultAsync(s => s.Id == SiteSetting.SingletonId, cancellationToken);

        if (entity is null || string.IsNullOrWhiteSpace(entity.LogoPath))
        {
            return Result.Ok<string?>(null);
        }

        if (request.RowVersion != 0 && entity.RowVersion != request.RowVersion)
        {
            return Result.Fail<string?>(AppError.Conflict(
                "settings.concurrency",
                "Site settings were modified by another user. Reload and try again."));
        }

        string? previousLogoPath = entity.LogoPath;
        entity.LogoPath = null;

        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Result.Fail<string?>(AppError.Conflict(
                "settings.concurrency",
                "Site settings were modified by another user. Reload and try again."));
        }

        cache.Remove(GetSiteSettingsHandler.CacheKey);

        await auditWriter.WriteAsync(
            action: "settings.logo_removed",
            entityType: "SiteSetting",
            entityId: entity.Id.ToString("D"),
            summary: "Removed brand logo.",
            cancellationToken: cancellationToken);

        return Result.Ok<string?>(previousLogoPath);
    }
}
