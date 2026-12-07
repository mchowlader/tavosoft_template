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
/// Accepts an atomic single-use Staff invite token, sets the Staff password (enforcing password policy), and activates the account.
/// </summary>
public sealed class AcceptStaffInviteHandler(
    AppDbContext dbContext,
    UserManager<AppUser> userManager,
    TransactionRunner transactionRunner,
    IPermissionService permissionService,
    IAuditWriter auditWriter,
    IClock clock)
{
    public async Task<Result<Guid>> HandleAsync(
        AcceptStaffInviteRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        IReadOnlyDictionary<string, string[]> errors = DtoValidator.Validate(request);
        if (errors.Count > 0)
        {
            return Result.Fail<Guid>(AppError.Validation(errors));
        }

        string tokenHash = ActionTokenCrypto.ComputeSha256Hex(request.Token);
        DateTimeOffset now = clock.UtcNow;

        Result<Guid> txResult = await transactionRunner.ExecuteAsync(async ct =>
        {
            int consumed = await dbContext.UserActionTokens
                .Where(t => t.TokenHash == tokenHash
                    && t.Purpose == TokenPurpose.StaffInvite
                    && t.UsedAtUtc == null
                    && t.ExpiresAtUtc > now)
                .ExecuteUpdateAsync(s => s.SetProperty(t => t.UsedAtUtc, now), ct);

            if (consumed != 1)
            {
                return Result.Fail<Guid>(AppError.Validation(
                    "Invitation token is invalid or has expired."));
            }

            AppUser? staffUser = await dbContext.UserActionTokens
                .Where(t => t.TokenHash == tokenHash && t.Purpose == TokenPurpose.StaffInvite)
                .Select(t => t.User)
                .FirstOrDefaultAsync(ct);

            if (staffUser is null
                || staffUser.UserType != UserType.Staff
                || !string.IsNullOrEmpty(staffUser.PasswordHash))
            {
                return Result.Fail<Guid>(AppError.Validation(
                    "Invitation token is invalid or has expired."));
            }

            IdentityResult passwordResult = await userManager.AddPasswordAsync(staffUser, request.Password);
            if (!passwordResult.Succeeded)
            {
                return Result.Fail<Guid>(AppError.Validation(
                    "Password does not meet security requirements.",
                    new Dictionary<string, string[]>
                    {
                        [nameof(request.Password)] = passwordResult.Errors.Select(e => e.Description).ToArray()
                    }));
            }

            staffUser.IsActive = true;
            staffUser.EmailConfirmed = true;

            IdentityResult updateResult = await userManager.UpdateAsync(staffUser);
            if (!updateResult.Succeeded)
            {
                throw new InvalidOperationException(string.Join("; ", updateResult.Errors.Select(e => e.Description)));
            }

            IdentityResult stampResult = await userManager.UpdateSecurityStampAsync(staffUser);
            if (!stampResult.Succeeded)
            {
                throw new InvalidOperationException(string.Join("; ", stampResult.Errors.Select(e => e.Description)));
            }

            await dbContext.UserActionTokens
                .Where(t => t.UserId == staffUser.Id && t.Purpose == TokenPurpose.StaffInvite && t.UsedAtUtc == null)
                .ExecuteUpdateAsync(s => s.SetProperty(t => t.UsedAtUtc, now), ct);

            return Result.Ok(staffUser.Id);
        }, cancellationToken);

        if (txResult.IsFailure)
        {
            return txResult;
        }

        Guid staffUserId = txResult.Value;
        permissionService.InvalidateUser(staffUserId);

        await auditWriter.WriteAsync(
            action: "staff.invite.accepted",
            entityType: "User",
            entityId: staffUserId.ToString(),
            summary: "Staff accepted invitation and set password.",
            overrideActorUserId: staffUserId,
            actorType: nameof(UserType.Staff),
            cancellationToken: cancellationToken);

        return txResult;
    }
}
