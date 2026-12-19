using Microsoft.EntityFrameworkCore;
using TavoSoft.App.Common.Results;
using TavoSoft.App.Data;
using TavoSoft.App.Data.Entities;
using TavoSoft.Contracts.Common;
using TavoSoft.Contracts.Common.Validation;
using TavoSoft.Contracts.Features.Customers;

namespace TavoSoft.App.Features.Customers;

public sealed class ListCustomersHandler(AppDbContext dbContext)
{
    public async Task<Result<PagedResult<CustomerListItemDto>>> HandleAsync(
        PagedRequest request,
        string? status = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        IReadOnlyDictionary<string, string[]> errors = DtoValidator.Validate(request);
        if (errors.Count > 0)
        {
            return Result.Fail<PagedResult<CustomerListItemDto>>(AppError.Validation(errors));
        }

        IQueryable<AppUser> query = dbContext.Users
            .AsNoTracking()
            .Where(u => u.UserType == UserType.Customer);

        if (string.Equals(status, "active", StringComparison.OrdinalIgnoreCase))
        {
            query = query.Where(u => u.IsActive);
        }
        else if (string.Equals(status, "disabled", StringComparison.OrdinalIgnoreCase))
        {
            query = query.Where(u => !u.IsActive);
        }

        if (!string.IsNullOrWhiteSpace(request.Search))
        {
            string pattern = $"%{SqlLikeHelper.EscapeLikePattern(request.Search.Trim())}%";
            query = query.Where(u =>
                EF.Functions.ILike(u.FullName, pattern, "\\")
                || (u.Email != null && EF.Functions.ILike(u.Email, pattern, "\\"))
                || (u.PhoneNumber != null && EF.Functions.ILike(u.PhoneNumber, pattern, "\\")));
        }

        IOrderedQueryable<AppUser> ordered = request.SortBy?.ToLowerInvariant() switch
        {
            "name" when request.SortDesc => query.OrderByDescending(u => u.FullName).ThenByDescending(u => u.Id),
            "name" => query.OrderBy(u => u.FullName).ThenBy(u => u.Id),
            "last_login" when request.SortDesc => query.OrderBy(u => u.LastLoginAtUtc == null).ThenBy(u => u.LastLoginAtUtc).ThenBy(u => u.Id),
            "last_login" => query.OrderByDescending(u => u.LastLoginAtUtc.HasValue).ThenByDescending(u => u.LastLoginAtUtc).ThenByDescending(u => u.Id),
            "created" when request.SortDesc => query.OrderBy(u => u.CreatedAtUtc).ThenBy(u => u.Id),
            _ => query.OrderByDescending(u => u.CreatedAtUtc).ThenByDescending(u => u.Id)
        };

        PagedResult<CustomerListItemDto> paged = await ordered
            .Select(u => new CustomerListItemDto(
                u.Id,
                u.FullName,
                u.Email ?? string.Empty,
                u.PhoneNumber,
                u.IsActive,
                u.CreatedAtUtc,
                u.LastLoginAtUtc))
            .ToPagedResultAsync(request, cancellationToken);

        return Result.Ok(paged);
    }
}
