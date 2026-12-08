using Microsoft.EntityFrameworkCore;
using TavoSoft.App.Data;
using TavoSoft.App.Data.Entities;

namespace TavoSoft.App.Features.Staff;

internal static class StaffSecurityGuard
{
    public static Task<bool> IsActiveSystemOwnerAsync(
        AppDbContext dbContext,
        Guid userId,
        CancellationToken cancellationToken)
    {
        if (userId == Guid.Empty)
        {
            return Task.FromResult(false);
        }

        return dbContext.UserRoles
            .AsNoTracking()
            .Where(ur => ur.UserId == userId)
            .Join(dbContext.Roles.AsNoTracking().Where(r => r.IsSystem), ur => ur.RoleId, r => r.Id, (ur, _) => ur.UserId)
            .Join(dbContext.Users.AsNoTracking().Where(u => u.IsActive && u.UserType == UserType.Staff && !string.IsNullOrEmpty(u.PasswordHash)), uid => uid, u => u.Id, (uid, _) => uid)
            .AnyAsync(cancellationToken);
    }

    public static Task<int> CountOtherActiveOwnersAsync(
        AppDbContext dbContext,
        Guid excludedUserId,
        CancellationToken cancellationToken) =>
        dbContext.UserRoles
            .AsNoTracking()
            .Where(ur => ur.UserId != excludedUserId)
            .Join(dbContext.Roles.AsNoTracking().Where(r => r.IsSystem), ur => ur.RoleId, r => r.Id, (ur, _) => ur.UserId)
            .Join(dbContext.Users.AsNoTracking().Where(u => u.IsActive && u.UserType == UserType.Staff && !string.IsNullOrEmpty(u.PasswordHash)), uid => uid, u => u.Id, (uid, _) => uid)
            .Distinct()
            .CountAsync(cancellationToken);
}
