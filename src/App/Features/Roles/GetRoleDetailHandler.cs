using Microsoft.EntityFrameworkCore;
using TavoSoft.App.Common.Results;
using TavoSoft.App.Data;
using TavoSoft.Contracts.Features.Roles;

namespace TavoSoft.App.Features.Roles;

public sealed class GetRoleDetailHandler(AppDbContext dbContext)
{
    public async Task<Result<RoleDetailDto>> HandleAsync(
        Guid roleId,
        CancellationToken cancellationToken = default)
    {
        if (roleId == Guid.Empty)
        {
            return Result.Fail<RoleDetailDto>(AppError.NotFound("roles.not_found", "Role not found."));
        }

        var role = await dbContext.Roles
            .AsNoTracking()
            .Where(r => r.Id == roleId)
            .Select(r => new
            {
                r.Id,
                Name = r.Name ?? string.Empty,
                r.Description,
                r.IsSystem
            })
            .FirstOrDefaultAsync(cancellationToken);

        if (role is null)
        {
            return Result.Fail<RoleDetailDto>(AppError.NotFound("roles.not_found", "Role not found."));
        }

        string[] permissionCodes = await dbContext.RolePermissions
            .AsNoTracking()
            .Where(rp => rp.RoleId == role.Id)
            .OrderBy(rp => rp.PermissionCode)
            .Select(rp => rp.PermissionCode)
            .ToArrayAsync(cancellationToken);

        return Result.Ok(new RoleDetailDto(
            role.Id,
            role.Name,
            role.Description,
            role.IsSystem,
            permissionCodes));
    }
}
