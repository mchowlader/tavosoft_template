using Microsoft.EntityFrameworkCore;
using TavoSoft.App.Common.Notifications;
using TavoSoft.App.Common.Request;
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
/// Invalidates any prior unused invite token and issues a fresh 24h single-use invitation link for a pending Staff account.
/// </summary>
public sealed class ResendStaffInviteHandler(
    AppDbContext dbContext,
    TransactionRunner transactionRunner,
    IEmailSender emailSender,
    IPublicUrlBuilder publicUrlBuilder,
    IRequestContext requestContext,
    IAuditWriter auditWriter,
    IClock clock)
{
    public async Task<Result<StaffInviteResultDto>> HandleAsync(
        Guid actorUserId,
        ResendStaffInviteRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        IReadOnlyDictionary<string, string[]> errors = DtoValidator.Validate(request);
        if (errors.Count > 0)
        {
            return Result.Fail<StaffInviteResultDto>(AppError.Validation(errors));
        }

        if (actorUserId == Guid.Empty)
        {
            return Result.Fail<StaffInviteResultDto>(AppError.Forbidden(
                "auth.actor_required",
                "Authenticated actor context is required."));
        }

        var staff = await dbContext.Users
            .AsNoTracking()
            .Where(u => u.Id == request.StaffUserId && u.UserType == UserType.Staff)
            .Select(u => new
            {
                u.Id,
                u.FullName,
                u.Email,
                u.IsActive,
                HasPassword = u.PasswordHash != null
            })
            .FirstOrDefaultAsync(cancellationToken);

        if (staff is null)
        {
            return Result.Fail<StaffInviteResultDto>(AppError.NotFound(
                "staff.not_found",
                "Staff member not found."));
        }

        if (staff.HasPassword || staff.IsActive)
        {
            return Result.Fail<StaffInviteResultDto>(AppError.Conflict(
                "staff.already_activated",
                "This staff account has already accepted its invitation."));
        }

        if (string.IsNullOrWhiteSpace(staff.Email))
        {
            return Result.Fail<StaffInviteResultDto>(AppError.Validation(
                "Staff member does not have a valid email address."));
        }

        DateTimeOffset now = clock.UtcNow;
        DateTimeOffset expiresAtUtc = now.Add(InviteStaffHandler.InviteLifetime);
        (string rawToken, string tokenHash) = ActionTokenCrypto.GenerateTokenPair();

        await transactionRunner.ExecuteAsync(async ct =>
        {
            await dbContext.UserActionTokens
                .Where(t => t.UserId == staff.Id
                    && t.Purpose == TokenPurpose.StaffInvite
                    && t.UsedAtUtc == null)
                .ExecuteUpdateAsync(s => s.SetProperty(t => t.UsedAtUtc, now), ct);

            dbContext.UserActionTokens.Add(new UserActionToken
            {
                Id = Guid.CreateVersion7(),
                UserId = staff.Id,
                Purpose = TokenPurpose.StaffInvite,
                TokenHash = tokenHash,
                ExpiresAtUtc = expiresAtUtc,
                CreatedAtUtc = now,
                CreatedBy = actorUserId,
                CreatedIp = requestContext.ClientIp
            });

            await dbContext.SaveChangesAsync(ct);
            return true;
        }, cancellationToken);

        string acceptLink = publicUrlBuilder.Build($"/staff/accept-invite?token={Uri.EscapeDataString(rawToken)}");
        try
        {
            await emailSender.SendAsync(
                EmailTemplateBuilder.BuildActionEmail(
                    toEmail: staff.Email,
                    subject: "TavoSoft Staff Invitation",
                    greeting: $"Hello {staff.FullName},",
                    introLine: "Here is your new TavoSoft staff invitation link. Any earlier invitation link has been invalidated.",
                    actionLabel: "Accept Invitation & Set Password",
                    actionUrl: acceptLink,
                    expiryNote: "This invitation link expires in 24 hours and can only be used once.",
                    manualToken: rawToken),
                cancellationToken);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            await auditWriter.WriteAsync(
                action: "staff.invite.resend_failed",
                entityType: "User",
                entityId: staff.Id.ToString(),
                summary: $"Failed to deliver resent staff invitation to {staff.Email} via SMTP.",
                overrideActorUserId: actorUserId,
                cancellationToken: CancellationToken.None);

            return Result.Fail<StaffInviteResultDto>(AppError.Unexpected(
                "email.delivery_failed",
                "Failed to send invitation email. Please check SMTP settings and try again."));
        }

        await auditWriter.WriteAsync(
            action: "staff.invite.resent",
            entityType: "User",
            entityId: staff.Id.ToString(),
            summary: $"Resent staff invitation to {staff.Email}.",
            overrideActorUserId: actorUserId,
            cancellationToken: cancellationToken);

        return Result.Ok(new StaffInviteResultDto(staff.Id, staff.Email, expiresAtUtc));
    }
}
