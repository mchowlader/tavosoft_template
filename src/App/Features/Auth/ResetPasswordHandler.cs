using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using TavoSoft.App.Common.Notifications;
using TavoSoft.App.Common.Results;
using TavoSoft.App.Common.Security;
using TavoSoft.App.Common.Time;
using TavoSoft.App.Data;
using TavoSoft.App.Data.Entities;
using TavoSoft.App.Features.Audit;
using TavoSoft.Contracts.Common.Validation;
using TavoSoft.Contracts.Features.Auth;

namespace TavoSoft.App.Features.Auth;

/// <summary>
/// Completes password reset using an atomic single-use hashed token, rotates SecurityStamp,
/// revokes all sessions, sends security notification, and NEVER auto-signs in.
/// </summary>
public sealed class ResetPasswordHandler(
    AppDbContext dbContext,
    UserManager<AppUser> userManager,
    TransactionRunner transactionRunner,
    IEmailSender emailSender,
    IAuditWriter auditWriter,
    IClock clock)
{
    public async Task<Result> HandleAsync(
        ResetPasswordRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        IReadOnlyDictionary<string, string[]> errors = DtoValidator.Validate(request);
        if (errors.Count > 0)
        {
            return Result.Fail(AppError.Validation(errors));
        }

        string tokenHash = ActionTokenCrypto.ComputeSha256Hex(request.Token);
        DateTimeOffset now = clock.UtcNow;

        Result<ResetTarget> txResult = await transactionRunner.ExecuteAsync(async ct =>
        {
            int consumed = await dbContext.UserActionTokens
                .Where(t => t.TokenHash == tokenHash
                    && t.Purpose == TokenPurpose.PasswordReset
                    && t.UsedAtUtc == null
                    && t.ExpiresAtUtc > now)
                .ExecuteUpdateAsync(s => s.SetProperty(t => t.UsedAtUtc, now), ct);

            if (consumed != 1)
            {
                return Result.Fail<ResetTarget>(AppError.Validation(
                    "Password reset token is invalid or has expired."));
            }

            AppUser? user = await dbContext.UserActionTokens
                .Where(t => t.TokenHash == tokenHash && t.Purpose == TokenPurpose.PasswordReset)
                .Select(t => t.User)
                .FirstOrDefaultAsync(ct);

            if (user is null || !user.IsActive)
            {
                return Result.Fail<ResetTarget>(AppError.Validation(
                    "Password reset token is invalid or has expired."));
            }

            string identityResetToken = await userManager.GeneratePasswordResetTokenAsync(user);
            IdentityResult resetResult = await userManager.ResetPasswordAsync(
                user,
                identityResetToken,
                request.NewPassword);

            if (!resetResult.Succeeded)
            {
                return Result.Fail<ResetTarget>(AppError.Validation(
                    "Password does not meet security requirements.",
                    new Dictionary<string, string[]>
                    {
                        [nameof(request.NewPassword)] = resetResult.Errors.Select(e => e.Description).ToArray()
                    }));
            }

            IdentityResult stampResult = await userManager.UpdateSecurityStampAsync(user);
            if (!stampResult.Succeeded)
            {
                throw new InvalidOperationException(string.Join("; ", stampResult.Errors.Select(e => e.Description)));
            }

            if (user.LockoutEnd is not null)
            {
                IdentityResult unlockResult = await userManager.SetLockoutEndDateAsync(user, null);
                if (!unlockResult.Succeeded)
                {
                    throw new InvalidOperationException(string.Join("; ", unlockResult.Errors.Select(e => e.Description)));
                }
            }

            if (user.AccessFailedCount > 0)
            {
                IdentityResult resetFailedResult = await userManager.ResetAccessFailedCountAsync(user);
                if (!resetFailedResult.Succeeded)
                {
                    throw new InvalidOperationException(string.Join("; ", resetFailedResult.Errors.Select(e => e.Description)));
                }
            }

            await dbContext.UserActionTokens
                .Where(t => t.UserId == user.Id && t.Purpose == TokenPurpose.PasswordReset && t.UsedAtUtc == null)
                .ExecuteUpdateAsync(s => s.SetProperty(t => t.UsedAtUtc, now), ct);

            return Result.Ok(new ResetTarget(user.Id, user.Email, user.UserType));
        }, cancellationToken);

        if (txResult.IsFailure)
        {
            return txResult;
        }

        ResetTarget target = txResult.Value;

        if (!string.IsNullOrWhiteSpace(target.Email))
        {
            try
            {
                await emailSender.SendAsync(
                    EmailTemplateBuilder.BuildNotificationEmail(
                        toEmail: target.Email,
                        subject: "Security Alert: Password Reset Completed",
                        greeting: "Hello,",
                        bodyLine: "Your TavoSoft password has been reset successfully and all previous sessions have been signed out. You can now sign in with your new password.",
                        securityFooter: "If you did not authorize this reset, contact your administrator immediately."),
                    cancellationToken);
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                // SmtpEmailSender logs the delivery error; password reset already committed.
            }
        }

        await auditWriter.WriteAsync(
            action: "auth.password.reset",
            entityType: "User",
            entityId: target.UserId.ToString(),
            summary: "Password reset completed via single-use token; sessions revoked.",
            overrideActorUserId: target.UserId,
            actorType: target.UserType.ToString(),
            cancellationToken: CancellationToken.None);

        return Result.Ok();
    }

    private sealed record ResetTarget(Guid UserId, string? Email, UserType UserType);
}
