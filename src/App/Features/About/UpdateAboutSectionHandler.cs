using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using TavoSoft.App.Common.Results;
using TavoSoft.App.Data;
using TavoSoft.App.Data.Entities;
using TavoSoft.App.Features.Audit;
using TavoSoft.Contracts.Common.Validation;
using TavoSoft.Contracts.Features.About;

namespace TavoSoft.App.Features.About;

public sealed record UpdateAboutSectionResult(
    AboutSectionDetailDto Section,
    string? ReplacedOrRemovedImagePath);

public sealed class UpdateAboutSectionHandler(
    AppDbContext dbContext,
    IMemoryCache cache,
    IAuditWriter auditWriter)
{
    public async Task<Result<UpdateAboutSectionResult>> HandleAsync(
        UpdateAboutSectionRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        IReadOnlyDictionary<string, string[]> errors = DtoValidator.Validate(request);
        if (errors.Count > 0)
        {
            return Result.Fail<UpdateAboutSectionResult>(AppError.Validation(errors));
        }

        AboutSection? entity = await dbContext.AboutSections
            .FirstOrDefaultAsync(x => x.Id == request.Id, cancellationToken);

        if (entity is null)
        {
            return Result.Fail<UpdateAboutSectionResult>(AppError.NotFound("about.not_found", "About section not found."));
        }

        if (request.RowVersion == 0 || entity.RowVersion != request.RowVersion)
        {
            return Result.Fail<UpdateAboutSectionResult>(AppError.Conflict(
                "about.concurrency_conflict",
                "This section was modified by another user. Please reload and try again."));
        }

        dbContext.Entry(entity).Property(e => e.RowVersion).OriginalValue = request.RowVersion;

        string? previousImagePath = entity.ImagePath;
        string? oldImageToDelete = null;

        if (!string.IsNullOrWhiteSpace(request.ImagePath))
        {
            string trimmed = request.ImagePath.Trim();
            if (trimmed.StartsWith("/uploads/about/", StringComparison.Ordinal))
            {
                if (!string.Equals(previousImagePath, trimmed, StringComparison.OrdinalIgnoreCase))
                {
                    oldImageToDelete = previousImagePath;
                }

                entity.ImagePath = trimmed;
            }
        }
        else if (request.RemoveImage)
        {
            oldImageToDelete = previousImagePath;
            entity.ImagePath = null;
        }

        entity.Title = request.Title.Trim();
        entity.Badge = string.IsNullOrWhiteSpace(request.Badge) ? null : request.Badge.Trim();
        entity.Body = request.Body.Trim();
        entity.ImageAlignment = string.Equals(request.ImageAlignment, AboutImageAlignment.Left, StringComparison.Ordinal)
            ? AboutImageAlignment.Left
            : AboutImageAlignment.Right;
        entity.DisplayOrder = request.DisplayOrder;
        entity.IsActive = request.IsActive;

        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Result.Fail<UpdateAboutSectionResult>(AppError.Conflict(
                "about.concurrency_conflict",
                "This section was modified by another user. Please reload and try again."));
        }

        cache.Remove(ListPublicAboutSectionsHandler.CacheKey);

        await auditWriter.WriteAsync(
            action: "about.updated",
            entityType: "AboutSection",
            entityId: entity.Id.ToString("D"),
            summary: $"Updated About section '{entity.Title}' (active={entity.IsActive}).",
            cancellationToken: cancellationToken);

        AboutSectionDetailDto dto = new(
            entity.Id,
            entity.Title,
            entity.Badge,
            entity.Body,
            entity.ImagePath,
            entity.ImageAlignment,
            entity.DisplayOrder,
            entity.IsActive,
            entity.CreatedAtUtc,
            entity.UpdatedAtUtc,
            entity.RowVersion);

        return Result.Ok(new UpdateAboutSectionResult(dto, oldImageToDelete));
    }
}
