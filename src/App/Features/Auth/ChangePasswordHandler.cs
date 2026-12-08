using Microsoft.AspNetCore.Identity;
using TavoSoft.App.Common.Notifications;
using TavoSoft.App.Common.Results;
using TavoSoft.App.Data.Entities;
using TavoSoft.App.Features.Audit;
using TavoSoft.Contracts.Common.Validation;
using TavoSoft.Contracts.Features.Auth;

namespace TavoSoft.App.Features.Auth;

public sealed class ChangePasswordHandler(
    UserManager<AppUser> userManager,
    IEmailSender emailSender,
    IAuditWriter auditWriter)
{
    public async Task<Result> HandleAsync(
        Guid currentUserId,
        ChangePasswordRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        IReadOnlyDictionary<string, string[]> errors = DtoValidator.Validate(request);
        if (errors.Count > 0)
        {
            return Result.Fail(AppError.Validation(errors));
        }

        AppUser? user = await userManager.FindByIdAsync(currentUserId.ToString());
        if (user is null || !user.IsActive)
        {
            return Result.Fail(AppError.Unauthorized("auth.unauthorized", "User session is invalid."));
        }

        IdentityResult changeResult = await userManager.ChangePasswordAsync(
            user,
            request.CurrentPassword,
            request.NewPassword);

        if (!changeResult.Succeeded)
        {
            return Result.Fail(AppError.Validation(
                "Password change failed.",
                new Dictionary<string, string[]>
                {
                    [string.Empty] = changeResult.Errors.Select(e => e.Description).ToArray()
                }));
        }

        // SecurityStamp is automatically rotated by Identity ChangePasswordAsync, invalidating other sessions.
        if (!string.IsNullOrWhiteSpace(user.Email))
        {
            try
            {
                await emailSender.SendAsync(
                    EmailTemplateBuilder.BuildNotificationEmail(
                        toEmail: user.Email,
                        subject: "Security Alert: Password Changed",
                        greeting: $"Hello {user.FullName},",
                        bodyLine: "Your TavoSoft account password was changed and other active sessions were signed out.",
                        securityFooter: "If you did not make this change, reset your password or contact your administrator immediately."),
                    cancellationToken);
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                // SmtpEmailSender logs the delivery error; password change already committed.
            }
        }

        await auditWriter.WriteAsync(
            action: "auth.password.changed",
            entityType: "User",
            entityId: user.Id.ToString(),
            summary: "User changed password and rotated security stamp.",
            overrideActorUserId: user.Id,
            actorType: user.UserType.ToString(),
            cancellationToken: CancellationToken.None);

        return Result.Ok();
    }
}
