using Microsoft.EntityFrameworkCore;
using TavoSoft.App.Common.Results;
using TavoSoft.App.Data;
using TavoSoft.App.Data.Entities;
using TavoSoft.App.Features.Audit;
using TavoSoft.Contracts.Common.Validation;
using TavoSoft.Contracts.Features.Categories;

namespace TavoSoft.App.Features.Categories;

public sealed class CreateCategoryHandler(
    AppDbContext dbContext,
    IAuditWriter auditWriter)
{
    public async Task<Result<Guid>> HandleAsync(
        CreateCategoryRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        IReadOnlyDictionary<string, string[]> errors = DtoValidator.Validate(request);
        if (errors.Count > 0)
        {
            return Result.Fail<Guid>(AppError.Validation(errors));
        }

        Guid id = Guid.CreateVersion7();
        string name = request.Name.Trim();
        string normalizedName = name.ToUpperInvariant();
        string slug = CategorySlugHelper.ResolveSlug(request.Slug, name, id);
        string? description = string.IsNullOrWhiteSpace(request.Description) ? null : request.Description.Trim();

        if (await dbContext.Categories.AsNoTracking().AnyAsync(c => c.NormalizedName == normalizedName, cancellationToken))
        {
            return Result.Fail<Guid>(new AppError(
                "categories.name_exists",
                "A category with this name already exists.",
                ErrorKind.Conflict,
                new Dictionary<string, string[]> { [nameof(request.Name)] = ["A category with this name already exists."] }));
        }

        if (await dbContext.Categories.AsNoTracking().AnyAsync(c => c.Slug == slug, cancellationToken))
        {
            if (string.IsNullOrWhiteSpace(request.Slug))
            {
                slug = CategorySlugHelper.AppendUniqueSuffix(slug, id);
            }
            else
            {
                return Result.Fail<Guid>(new AppError(
                    "categories.slug_exists",
                    "A category with this slug already exists.",
                    ErrorKind.Conflict,
                    new Dictionary<string, string[]> { [nameof(request.Slug)] = ["A category with this slug already exists."] }));
            }
        }

        Category entity = new()
        {
            Id = id,
            Name = name,
            NormalizedName = normalizedName,
            Slug = slug,
            Description = description,
            DisplayOrder = request.DisplayOrder,
            IsActive = request.IsActive
        };

        dbContext.Categories.Add(entity);

        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (PostgresExceptionHelper.IsUniqueViolation(ex))
        {
            return Result.Fail<Guid>(AppError.Conflict(
                "categories.duplicate",
                "A category with this name or slug already exists."));
        }

        await auditWriter.WriteAsync(
            action: "categories.created",
            entityType: "Category",
            entityId: entity.Id.ToString(),
            summary: $"Created category '{entity.Name}' (slug '{entity.Slug}').",
            cancellationToken: cancellationToken);

        return Result.Ok(entity.Id);
    }
}
