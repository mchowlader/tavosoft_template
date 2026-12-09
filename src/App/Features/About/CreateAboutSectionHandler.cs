using Microsoft.Extensions.Caching.Memory;
using TavoSoft.App.Common.Results;
using TavoSoft.App.Data;
using TavoSoft.App.Data.Entities;
using TavoSoft.App.Features.Audit;
using TavoSoft.Contracts.Common.Validation;
using TavoSoft.Contracts.Features.About;

namespace TavoSoft.App.Features.About;

public sealed class CreateAboutSectionHandler(
    AppDbContext dbContext,
    IMemoryCache cache,
    IAuditWriter auditWriter)
{
    public async Task<Result<Guid>> HandleAsync(
        CreateAboutSectionRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        IReadOnlyDictionary<string, string[]> errors = DtoValidator.Validate(request);
        if (errors.Count > 0)
        {
            return Result.Fail<Guid>(AppError.Validation(errors));
        }

        string? safeImagePath = null;
        if (!string.IsNullOrWhiteSpace(request.ImagePath))
        {
            string trimmed = request.ImagePath.Trim();
            if (trimmed.StartsWith("/uploads/about/", StringComparison.Ordinal))
            {
                safeImagePath = trimmed;
            }
        }

        AboutSection entity = new()
        {
            Id = Guid.CreateVersion7(),
            Title = request.Title.Trim(),
            Badge = string.IsNullOrWhiteSpace(request.Badge) ? null : request.Badge.Trim(),
            Body = request.Body.Trim(),
            ImagePath = safeImagePath,
            ImageAlignment = string.Equals(request.ImageAlignment, AboutImageAlignment.Left, StringComparison.Ordinal)
                ? AboutImageAlignment.Left
                : AboutImageAlignment.Right,
            DisplayOrder = request.DisplayOrder,
            IsActive = request.IsActive
        };

        dbContext.AboutSections.Add(entity);
        await dbContext.SaveChangesAsync(cancellationToken);

        cache.Remove(ListPublicAboutSectionsHandler.CacheKey);

        await auditWriter.WriteAsync(
            action: "about.created",
            entityType: "AboutSection",
            entityId: entity.Id.ToString("D"),
            summary: $"Created About section '{entity.Title}'.",
            cancellationToken: cancellationToken);

        return Result.Ok(entity.Id);
    }
}
