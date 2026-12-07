using Microsoft.EntityFrameworkCore;
using TavoSoft.App.Common.Security;
using TavoSoft.App.Data;
using TavoSoft.Contracts.Features.Auth;

namespace TavoSoft.App.Features.Auth;

public sealed class GetOwnerBootstrapStatusHandler(AppDbContext dbContext)
{
    public async Task<OwnerBootstrapStatusDto> HandleAsync(CancellationToken cancellationToken = default)
    {
        bool ownerExists = await dbContext.UserRoles
            .AsNoTracking()
            .Join(
                dbContext.Roles.AsNoTracking().Where(r => r.IsSystem && r.Name == PermissionSyncService.OwnerRoleName),
                ur => ur.RoleId,
                r => r.Id,
                (_, r) => r.Id)
            .AnyAsync(cancellationToken);

        return new OwnerBootstrapStatusDto(ownerExists);
    }
}
