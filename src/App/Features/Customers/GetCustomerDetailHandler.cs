using Microsoft.EntityFrameworkCore;
using TavoSoft.App.Common.Results;
using TavoSoft.App.Data;
using TavoSoft.App.Data.Entities;
using TavoSoft.Contracts.Features.Customers;

namespace TavoSoft.App.Features.Customers;

public sealed class GetCustomerDetailHandler(AppDbContext dbContext)
{
    public async Task<Result<CustomerDetailDto>> HandleAsync(
        Guid customerUserId,
        CancellationToken cancellationToken = default)
    {
        if (customerUserId == Guid.Empty)
        {
            return Result.Fail<CustomerDetailDto>(AppError.NotFound("customers.not_found", "Customer account not found."));
        }

        CustomerDetailDto? detail = await dbContext.Users
            .AsNoTracking()
            .Where(u => u.Id == customerUserId && u.UserType == UserType.Customer)
            .Select(u => new CustomerDetailDto(
                u.Id,
                u.FullName,
                u.Email ?? string.Empty,
                u.PhoneNumber,
                u.IsActive,
                u.EmailConfirmed,
                u.CreatedAtUtc,
                u.LastLoginAtUtc,
                u.LockoutEnd))
            .SingleOrDefaultAsync(cancellationToken);

        return detail is null
            ? Result.Fail<CustomerDetailDto>(AppError.NotFound("customers.not_found", "Customer account not found."))
            : Result.Ok(detail);
    }
}
