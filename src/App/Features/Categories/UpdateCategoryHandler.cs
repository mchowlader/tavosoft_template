using Microsoft.EntityFrameworkCore;
using TavoSoft.App.Common.Results;
using TavoSoft.App.Data;
using TavoSoft.App.Data.Entities;
using TavoSoft.App.Features.Audit;
using TavoSoft.Contracts.Common.Validation;
using TavoSoft.Contracts.Features.Categories;

namespace TavoSoft.App.Features.Categories;

public sealed class UpdateCategoryHandler(
    AppDbContext dbContext,
    IAuditWriter auditWriter)
{
    public async Task<Result<CategoryDetailDto>> HandleAsync(
        UpdateCategoryRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        IReadOnlyDictionary<string, string[]> errors = DtoValidator.Validate(request);
        if (errors.Count > 0)
        {
            return Result.Fail<CategoryDetailDto>(AppError.Validation(errors));
        }

        Category? entity = await dbContext.Categories
            .FirstOrDefaultAsync(c => c.Id == request.Id, cancellationToken);

        if (entity is null)
        {
            return Result.Fail<CategoryDetailDto>(AppError.NotFound("categories.not_found", "Category not found."));
        }

        if (request.RowVersion == 0 || entity.RowVersion != request.RowVersion)
        {
            return Result.Fail<CategoryDetailDto>(AppError.Conflict(
                "categories.concurrency_conflict",
                "This category was modified by another user. Please reload the latest values and try again."));
        }

        string name = request.Name.Trim();
        string normalizedName = name.ToUpperInvariant();
        string slug = CategorySlugHelper.ResolveSlug(request.Slug, name, entity.Id);
        string? description = string.IsNullOrWhiteSpace(request.Description) ? null : request.Description.Trim();

        if (await dbContext.Categories.AsNoTracking().AnyAsync(c => c.Id != entity.Id && c.NormalizedName == normalizedName, cancellationToken))
        {
            return Result.Fail<CategoryDetailDto>(new AppError(
                "categories.name_exists",
                "A category with this name already exists.",
                ErrorKind.Conflict,
                new Dictionary<string, string[]> { [nameof(request.Name)] = ["A category with this name already exists."] }));
        }

        if (await dbContext.Categories.AsNoTracking().AnyAsync(c => c.Id != entity.Id && c.Slug == slug, cancellationToken))
        {
            if (string.IsNullOrWhiteSpace(request.Slug))
            {
                slug = CategorySlugHelper.AppendUniqueSuffix(slug, entity.Id);
            }
            else
            {
                return Result.Fail<CategoryDetailDto>(new AppError(
                    "categories.slug_exists",
                    "A category with this slug already exists.",
                    ErrorKind.Conflict,
                    new Dictionary<string, string[]> { [nameof(request.Slug)] = ["A category with this slug already exists."] }));
            }
        }

        dbContext.Entry(entity).Property(e => e.RowVersion).OriginalValue = request.RowVersion;

        entity.Name = name;
        entity.NormalizedName = normalizedName;
        entity.Slug = slug;
        entity.Description = description;
        entity.DisplayOrder = request.DisplayOrder;
        entity.IsActive = request.IsActive;

        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Result.Fail<CategoryDetailDto>(AppError.Conflict(
                "categories.concurrency_conflict",
                "This category was modified by another user. Please reload the latest values and try again."));
        }
        catch (DbUpdateException ex) when (PostgresExceptionHelper.IsUniqueViolation(ex))
        {
            return Result.Fail<CategoryDetailDto>(AppError.Conflict(
                "categories.duplicate",
                "A category with this name or slug already exists."));
        }

        await auditWriter.WriteAsync(
            action: "categories.updated",
            entityType: "Category",
            entityId: entity.Id.ToString(),
            summary: $"Updated category '{entity.Name}' (slug '{entity.Slug}', active={entity.IsActive}).",
            cancellationToken: cancellationToken);

        return Result.Ok(new CategoryDetailDto(
            entity.Id,
            entity.Name,
            entity.Slug,
            entity.Description,
            entity.DisplayOrder,
            entity.IsActive,
            entity.CreatedAtUtc,
            entity.UpdatedAtUtc,
            entity.RowVersion));
    }
}
