using Microsoft.EntityFrameworkCore;
using TavoSoft.App.Common.Results;
using TavoSoft.App.Data;
using TavoSoft.App.Data.Entities;
using TavoSoft.App.Features.Audit;
using TavoSoft.Contracts.Common.Validation;
using TavoSoft.Contracts.Features.Categories;

namespace TavoSoft.App.Features.Categories;

public sealed class DeleteCategoryHandler(
    AppDbContext dbContext,
    IAuditWriter auditWriter)
{
    public async Task<Result> HandleAsync(
        DeleteCategoryRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        IReadOnlyDictionary<string, string[]> errors = DtoValidator.Validate(request);
        if (errors.Count > 0)
        {
            return Result.Fail(AppError.Validation(errors));
        }

        Category? entity = await dbContext.Categories
            .FirstOrDefaultAsync(c => c.Id == request.Id, cancellationToken);

        if (entity is null)
        {
            return Result.Fail(AppError.NotFound("categories.not_found", "Category not found."));
        }

        if (request.RowVersion == 0 || entity.RowVersion != request.RowVersion)
        {
            return Result.Fail(AppError.Conflict(
                "categories.concurrency_conflict",
                "This category was modified by another user. Please refresh the list and try again."));
        }

        dbContext.Entry(entity).Property(e => e.RowVersion).OriginalValue = request.RowVersion;

        string categoryName = entity.Name;
        dbContext.Categories.Remove(entity);

        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Result.Fail(AppError.Conflict(
                "categories.concurrency_conflict",
                "This category was modified by another user. Please refresh the list and try again."));
        }

        await auditWriter.WriteAsync(
            action: "categories.deleted",
            entityType: "Category",
            entityId: request.Id.ToString(),
            summary: $"Soft-deleted category '{categoryName}'.",
            cancellationToken: cancellationToken);

        return Result.Ok();
    }
}
