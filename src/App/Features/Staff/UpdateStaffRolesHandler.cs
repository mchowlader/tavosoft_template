using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using TavoSoft.App.Common.Results;
using TavoSoft.App.Common.Security;
using TavoSoft.App.Data;
using TavoSoft.App.Data.Entities;
using TavoSoft.App.Features.Audit;
using TavoSoft.Contracts.Common.Validation;
using TavoSoft.Contracts.Features.Staff;

namespace TavoSoft.App.Features.Staff;

/// <summary>
/// Updates roles assigned to a Staff user, enforcing Owner escalation protection, rejecting Customers, and protecting the last active system Owner.
/// </summary>
public sealed class UpdateStaffRolesHandler(
    AppDbContext dbContext,
    UserManager<AppUser> userManager,
    TransactionRunner transactionRunner,
    IPermissionService permissionService,
    IAuditWriter auditWriter)
{
    public async Task<Result> HandleAsync(
        Guid actorUserId,
        UpdateStaffRolesRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        IReadOnlyDictionary<string, string[]> errors = DtoValidator.Validate(request);
        if (errors.Count > 0)
        {
            return Result.Fail(AppError.Validation(errors));
        }

        if (actorUserId == Guid.Empty)
        {
            return Result.Fail(AppError.Forbidden(
                "auth.actor_required",
                "Authenticated actor context is required."));
        }

        IReadOnlyList<Guid> requestedRoleIds = request.RoleIds ?? [];
        Guid[] targetRoleIds = requestedRoleIds.Where(id => id != Guid.Empty).Distinct().ToArray();
        int assignedRoleCount = 0;

        Result txResult;
        try
        {
            txResult = await transactionRunner.ExecuteAsync(async ct =>
            {
                await dbContext.Database.ExecuteSqlInterpolatedAsync(
                    $"SELECT 1 FROM roles WHERE is_system = true FOR UPDATE",
                    ct);

                AppUser? user = await userManager.FindByIdAsync(request.StaffUserId.ToString());
                if (user is null)
                {
                    return Result.Fail(AppError.NotFound("staff.not_found", "User not found."));
                }

                if (user.UserType != UserType.Staff)
                {
                    return Result.Fail(AppError.Forbidden(
                        "staff.customer_cannot_hold_roles",
                        "Customer accounts cannot be assigned Staff roles."));
                }

                var targetRoles = targetRoleIds.Length == 0
                    ? []
                    : await dbContext.Roles
                        .AsNoTracking()
                        .Where(r => targetRoleIds.Contains(r.Id))
                        .Select(r => new { r.Id, r.IsSystem })
                        .ToListAsync(ct);

                if (targetRoles.Count != targetRoleIds.Length)
                {
                    return Result.Fail(AppError.Validation("One or more selected roles do not exist."));
                }

                bool targetCurrentlyOwner = await dbContext.UserRoles
                    .AsNoTracking()
                    .Where(ur => ur.UserId == user.Id)
                    .Join(dbContext.Roles.AsNoTracking().Where(r => r.IsSystem), ur => ur.RoleId, r => r.Id, (_, r) => r.Id)
                    .AnyAsync(ct);

                bool targetWillBeOwner = targetRoles.Any(r => r.IsSystem);

                if ((targetCurrentlyOwner || targetWillBeOwner)
                    && !await StaffSecurityGuard.IsActiveSystemOwnerAsync(dbContext, actorUserId, ct))
                {
                    return Result.Fail(AppError.Forbidden(
                        "roles.owner_required",
                        "Only an active system Owner can assign or modify system Owner roles."));
                }

                if (targetCurrentlyOwner && !targetWillBeOwner)
                {
                    int otherActiveOwners = await StaffSecurityGuard.CountOtherActiveOwnersAsync(
                        dbContext,
                        user.Id,
                        ct);

                    if (otherActiveOwners == 0)
                    {
                        return Result.Fail(AppError.Conflict(
                            "owner.last_owner_protected",
                            "Cannot remove the Owner role from the last active Owner."));
                    }
                }

                List<IdentityUserRole<Guid>> currentAssignments = await dbContext.UserRoles
                    .Where(ur => ur.UserId == user.Id)
                    .ToListAsync(ct);

                dbContext.UserRoles.RemoveRange(currentAssignments);

                foreach (Guid roleId in targetRoleIds)
                {
                    dbContext.UserRoles.Add(new IdentityUserRole<Guid>
                    {
                        UserId = user.Id,
                        RoleId = roleId
                    });
                }

                await dbContext.SaveChangesAsync(ct);

                IdentityResult stampResult = await userManager.UpdateSecurityStampAsync(user);
                if (!stampResult.Succeeded)
                {
                    throw new InvalidOperationException(string.Join("; ", stampResult.Errors.Select(e => e.Description)));
                }

                assignedRoleCount = targetRoles.Count;
                return Result.Ok();
            }, cancellationToken);
        }
        catch (DbUpdateException ex) when (PostgresExceptionHelper.IsUniqueViolation(ex))
        {
            return Result.Fail(AppError.Conflict(
                "staff.roles_conflict",
                "Role assignment conflicted with a concurrent update."));
        }

        if (txResult.IsFailure)
        {
            return txResult;
        }

        permissionService.InvalidateUser(request.StaffUserId);

        await auditWriter.WriteAsync(
            action: "staff.roles.updated",
            entityType: "User",
            entityId: request.StaffUserId.ToString(),
            summary: $"Updated staff role assignments ({assignedRoleCount} role(s)).",
            overrideActorUserId: actorUserId,
            cancellationToken: cancellationToken);

        return Result.Ok();
    }
}
