using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using TavoSoft.App.Common.Results;
using TavoSoft.App.Data;
using TavoSoft.App.Data.Entities;
using TavoSoft.App.Features.Audit;
using TavoSoft.Contracts.Common.Validation;
using TavoSoft.Contracts.Features.Staff;

namespace TavoSoft.App.Features.Staff;

/// <summary>
/// Updates basic Staff member details (FullName, PhoneNumber) with Owner protection and audit logging.
/// </summary>
public sealed class UpdateStaffHandler(
    AppDbContext dbContext,
    UserManager<AppUser> userManager,
    IAuditWriter auditWriter)
{
    public async Task<Result> HandleAsync(
        Guid actorUserId,
        UpdateStaffRequest request,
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

        AppUser? user = await userManager.FindByIdAsync(request.StaffUserId.ToString());
        if (user is null || user.UserType != UserType.Staff)
        {
            return Result.Fail(AppError.NotFound("staff.not_found", "Staff user not found."));
        }

        bool targetIsSystemOwner = await dbContext.UserRoles
            .AsNoTracking()
            .Where(ur => ur.UserId == user.Id)
            .Join(dbContext.Roles.AsNoTracking().Where(r => r.IsSystem), ur => ur.RoleId, r => r.Id, (_, r) => r.IsSystem)
            .AnyAsync(cancellationToken);

        if (targetIsSystemOwner
            && !await StaffSecurityGuard.IsActiveSystemOwnerAsync(dbContext, actorUserId, cancellationToken))
        {
            return Result.Fail(AppError.Forbidden(
                "roles.owner_required",
                "Only an active system Owner can edit an Owner account."));
        }

        user.FullName = request.FullName.Trim();
        user.PhoneNumber = string.IsNullOrWhiteSpace(request.PhoneNumber) ? null : request.PhoneNumber.Trim();

        IdentityResult updateResult = await userManager.UpdateAsync(user);
        if (!updateResult.Succeeded)
        {
            return Result.Fail(AppError.Validation(
                "Staff update failed.",
                new Dictionary<string, string[]>
                {
                    [string.Empty] = updateResult.Errors.Select(e => e.Description).ToArray()
                }));
        }

        await auditWriter.WriteAsync(
            action: "staff.updated",
            entityType: "User",
            entityId: user.Id.ToString(),
            summary: $"Updated staff details for {user.Email}.",
            overrideActorUserId: actorUserId,
            cancellationToken: cancellationToken);

        return Result.Ok();
    }
}
