using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using TavoSoft.App.Common.Results;
using TavoSoft.App.Common.Security;
using TavoSoft.App.Common.Time;
using TavoSoft.App.Data;
using TavoSoft.App.Data.Entities;
using TavoSoft.App.Features.Audit;
using TavoSoft.Contracts.Common.Validation;
using TavoSoft.Contracts.Features.Staff;

namespace TavoSoft.App.Features.Staff;

/// <summary>
/// Enables or disables a Staff user, enforcing Owner authorization, protecting the last active Owner, and immediately revoking active cookies on disable.
/// </summary>
public sealed class ToggleStaffStatusHandler(
    AppDbContext dbContext,
    UserManager<AppUser> userManager,
    TransactionRunner transactionRunner,
    IPermissionService permissionService,
    IAuditWriter auditWriter,
    IClock clock)
{
    public async Task<Result> HandleAsync(
        Guid actorUserId,
        ToggleStaffStatusRequest request,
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

        DateTimeOffset now = clock.UtcNow;

        Result txResult = await transactionRunner.ExecuteAsync(async ct =>
        {
            await dbContext.Database.ExecuteSqlInterpolatedAsync(
                $"SELECT 1 FROM roles WHERE is_system = true FOR UPDATE",
                ct);

            AppUser? user = await userManager.FindByIdAsync(request.StaffUserId.ToString());
            if (user is null || user.UserType != UserType.Staff)
            {
                return Result.Fail(AppError.NotFound("staff.not_found", "Staff user not found."));
            }

            bool isSystemOwner = await dbContext.UserRoles
                .AsNoTracking()
                .Where(ur => ur.UserId == user.Id)
                .Join(dbContext.Roles.AsNoTracking().Where(r => r.IsSystem), ur => ur.RoleId, r => r.Id, (_, r) => r.IsSystem)
                .AnyAsync(ct);

            if (isSystemOwner && !await StaffSecurityGuard.IsActiveSystemOwnerAsync(dbContext, actorUserId, ct))
            {
                return Result.Fail(AppError.Forbidden(
                    "roles.owner_required",
                    "Only an active system Owner can change the status of an Owner account."));
            }

            if (!request.IsActive && isSystemOwner)
            {
                int otherActiveOwners = await StaffSecurityGuard.CountOtherActiveOwnersAsync(
                    dbContext,
                    user.Id,
                    ct);

                if (otherActiveOwners == 0)
                {
                    return Result.Fail(AppError.Conflict(
                        "owner.last_owner_protected",
                        "Cannot disable the last active system Owner."));
                }
            }

            if (request.IsActive && string.IsNullOrEmpty(user.PasswordHash))
            {
                return Result.Fail(AppError.Conflict(
                    "staff.invite_pending",
                    "This staff member has not accepted the invitation yet. Resend the invite instead of enabling the account."));
            }

            user.IsActive = request.IsActive;
            user.LockoutEnd = request.IsActive ? null : DateTimeOffset.MaxValue;

            IdentityResult updateResult = await userManager.UpdateAsync(user);
            if (!updateResult.Succeeded)
            {
                throw new InvalidOperationException(string.Join("; ", updateResult.Errors.Select(e => e.Description)));
            }

            IdentityResult stampResult = await userManager.UpdateSecurityStampAsync(user);
            if (!stampResult.Succeeded)
            {
                throw new InvalidOperationException(string.Join("; ", stampResult.Errors.Select(e => e.Description)));
            }

            if (!request.IsActive)
            {
                await dbContext.UserActionTokens
                    .Where(t => t.UserId == user.Id && t.UsedAtUtc == null)
                    .ExecuteUpdateAsync(s => s.SetProperty(t => t.UsedAtUtc, now), ct);
            }

            return Result.Ok();
        }, cancellationToken);

        if (txResult.IsFailure)
        {
            return txResult;
        }

        permissionService.InvalidateUser(request.StaffUserId);

        await auditWriter.WriteAsync(
            action: request.IsActive ? "staff.enabled" : "staff.disabled",
            entityType: "User",
            entityId: request.StaffUserId.ToString(),
            summary: request.IsActive ? "Staff account enabled." : "Staff account disabled and sessions revoked.",
            overrideActorUserId: actorUserId,
            cancellationToken: cancellationToken);

        return Result.Ok();
    }
}
