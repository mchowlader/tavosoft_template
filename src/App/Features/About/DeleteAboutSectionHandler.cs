using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using TavoSoft.App.Common.Results;
using TavoSoft.App.Data;
using TavoSoft.App.Data.Entities;
using TavoSoft.App.Features.Audit;
using TavoSoft.Contracts.Common.Validation;
using TavoSoft.Contracts.Features.About;

namespace TavoSoft.App.Features.About;

public sealed class DeleteAboutSectionHandler(
    AppDbContext dbContext,
    IMemoryCache cache,
    IAuditWriter auditWriter)
{
    public async Task<Result<string?>> HandleAsync(
        DeleteAboutSectionRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        IReadOnlyDictionary<string, string[]> errors = DtoValidator.Validate(request);
        if (errors.Count > 0)
        {
            return Result.Fail<string?>(AppError.Validation(errors));
        }

        AboutSection? entity = await dbContext.AboutSections
            .FirstOrDefaultAsync(x => x.Id == request.Id, cancellationToken);

        if (entity is null)
        {
            return Result.Fail<string?>(AppError.NotFound("about.not_found", "About section not found."));
        }

        if (request.RowVersion == 0 || entity.RowVersion != request.RowVersion)
        {
            return Result.Fail<string?>(AppError.Conflict(
                "about.concurrency_conflict",
                "This section was modified by another user. Please refresh the list and try again."));
        }

        dbContext.Entry(entity).Property(e => e.RowVersion).OriginalValue = request.RowVersion;

        string title = entity.Title;
        string? imagePath = entity.ImagePath;
        dbContext.AboutSections.Remove(entity);

        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Result.Fail<string?>(AppError.Conflict(
                "about.concurrency_conflict",
                "This section was modified by another user. Please refresh the list and try again."));
        }

        cache.Remove(ListPublicAboutSectionsHandler.CacheKey);

        await auditWriter.WriteAsync(
            action: "about.deleted",
            entityType: "AboutSection",
            entityId: request.Id.ToString("D"),
            summary: $"Soft-deleted About section '{title}'.",
            cancellationToken: cancellationToken);

        return Result.Ok(imagePath);
    }
}
