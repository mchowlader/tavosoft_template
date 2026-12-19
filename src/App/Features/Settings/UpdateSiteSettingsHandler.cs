using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using TavoSoft.App.Common.Results;
using TavoSoft.App.Data;
using TavoSoft.App.Data.Entities;
using TavoSoft.App.Features.Audit;
using TavoSoft.Contracts.Common.Validation;
using TavoSoft.Contracts.Features.Settings;

namespace TavoSoft.App.Features.Settings;

public sealed class UpdateSiteSettingsHandler(
    AppDbContext dbContext,
    IMemoryCache cache,
    IAuditWriter auditWriter)
{
    public async Task<Result<SiteSettingsDto>> HandleAsync(
        UpdateSiteSettingsRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        IReadOnlyDictionary<string, string[]> errors = DtoValidator.Validate(request);
        if (errors.Count > 0)
        {
            return Result.Fail<SiteSettingsDto>(AppError.Validation(errors));
        }

        SiteSetting? entity = await dbContext.SiteSettings
            .SingleOrDefaultAsync(s => s.Id == SiteSetting.SingletonId, cancellationToken);

        bool isNew = entity is null;
        if (entity is null)
        {
            entity = new SiteSetting { Id = SiteSetting.SingletonId };
            dbContext.SiteSettings.Add(entity);
        }
        else if (request.RowVersion != 0 && entity.RowVersion != request.RowVersion)
        {
            return Result.Fail<SiteSettingsDto>(AppError.Conflict(
                "settings.concurrency",
                "Site settings were modified by another user. Reload and try again."));
        }

        entity.BusinessName = request.BusinessName.Trim();
        entity.Tagline = request.Tagline.Trim();
        entity.WhatsAppNumber = request.WhatsAppNumber.Trim();
        entity.SupportEmail = request.SupportEmail.Trim();
        entity.Address = string.IsNullOrWhiteSpace(request.Address) ? null : request.Address.Trim();
        entity.AboutContent = string.IsNullOrWhiteSpace(request.AboutContent) ? null : request.AboutContent.Trim();
        entity.CopyrightText = string.IsNullOrWhiteSpace(request.CopyrightText) ? null : request.CopyrightText.Trim();
        entity.AllowPublicRegistration = request.AllowPublicRegistration;
        if (!string.IsNullOrWhiteSpace(request.LogoPath))
        {
            string trimmedLogoPath = request.LogoPath.Trim();
            if (trimmedLogoPath.StartsWith("/uploads/branding/", StringComparison.Ordinal))
            {
                entity.LogoPath = trimmedLogoPath;
            }
        }

        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Result.Fail<SiteSettingsDto>(AppError.Conflict(
                "settings.concurrency",
                "Site settings were modified by another user. Reload and try again."));
        }

        cache.Remove(GetSiteSettingsHandler.CacheKey);

        await auditWriter.WriteAsync(
            action: "settings.updated",
            entityType: "SiteSetting",
            entityId: entity.Id.ToString("D"),
            summary: isNew ? "Initialized site and contact settings." : "Updated site and contact settings.",
            cancellationToken: cancellationToken);

        return Result.Ok(new SiteSettingsDto(
            entity.BusinessName,
            entity.Tagline,
            entity.WhatsAppNumber,
            entity.SupportEmail,
            entity.Address,
            entity.AboutContent,
            entity.LogoPath,
            entity.CopyrightText,
            entity.RowVersion,
            entity.AllowPublicRegistration));
    }
}
