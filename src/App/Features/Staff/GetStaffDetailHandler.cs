using Microsoft.EntityFrameworkCore;
using TavoSoft.App.Common.Results;
using TavoSoft.App.Data;
using TavoSoft.App.Data.Entities;
using TavoSoft.Contracts.Features.Staff;

namespace TavoSoft.App.Features.Staff;

public sealed class GetStaffDetailHandler(AppDbContext dbContext)
{
    public async Task<Result<StaffDetailDto>> HandleAsync(
        Guid staffUserId,
        CancellationToken cancellationToken = default)
    {
        if (staffUserId == Guid.Empty)
        {
            return Result.Fail<StaffDetailDto>(AppError.NotFound("staff.not_found", "Staff user not found."));
        }

        var staff = await dbContext.Users
            .AsNoTracking()
            .Where(u => u.Id == staffUserId && u.UserType == UserType.Staff)
            .Select(u => new
            {
                u.Id,
                u.FullName,
                Email = u.Email ?? string.Empty,
                u.PhoneNumber,
                u.IsActive,
                HasAcceptedInvite = u.PasswordHash != null,
                u.CreatedAtUtc
            })
            .FirstOrDefaultAsync(cancellationToken);

        if (staff is null)
        {
            return Result.Fail<StaffDetailDto>(AppError.NotFound("staff.not_found", "Staff user not found."));
        }

        var assignedRoles = await dbContext.UserRoles
            .AsNoTracking()
            .Where(ur => ur.UserId == staff.Id)
            .Join(
                dbContext.Roles.AsNoTracking(),
                ur => ur.RoleId,
                r => r.Id,
                (ur, r) => new { r.Id, Name = r.Name ?? string.Empty })
            .OrderBy(r => r.Name)
            .ToListAsync(cancellationToken);

        return Result.Ok(new StaffDetailDto(
            staff.Id,
            staff.FullName,
            staff.Email,
            staff.IsActive,
            staff.HasAcceptedInvite,
            staff.CreatedAtUtc,
            assignedRoles.Select(r => r.Id).ToArray(),
            assignedRoles.Select(r => r.Name).ToArray(),
            staff.PhoneNumber));
    }
}
