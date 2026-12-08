using Microsoft.AspNetCore.Identity;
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
/// Creates a Staff user without a password (inactive until invite accepted) and sends a 24h single-use hashed invite token via email.
/// </summary>
public sealed class InviteStaffHandler(
    AppDbContext dbContext,
    UserManager<AppUser> userManager,
    TransactionRunner transactionRunner,
    IPermissionService permissionService,
    IEmailSender emailSender,
    IPublicUrlBuilder publicUrlBuilder,
    IRequestContext requestContext,
    IAuditWriter auditWriter,
    IClock clock)
{
    public static readonly TimeSpan InviteLifetime = TimeSpan.FromHours(24);

    public async Task<Result<StaffInviteResultDto>> HandleAsync(
        Guid actorUserId,
        InviteStaffRequest request,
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

        string email = request.Email.Trim();
        AppUser? existing = await userManager.FindByEmailAsync(email);
        if (existing is not null)
        {
            return Result.Fail<StaffInviteResultDto>(AppError.Conflict(
                "staff.email_exists",
                "A user with this email already exists."));
        }

        IReadOnlyList<Guid> requestedRoleIds = request.RoleIds ?? [];
        Guid[] distinctRoleIds = requestedRoleIds.Where(id => id != Guid.Empty).Distinct().ToArray();
        string[] roleNamesToAssign = [];

        if (distinctRoleIds.Length > 0)
        {
            if (!await permissionService.HasPermissionAsync(actorUserId, StaffPermissions.AssignRoles, cancellationToken))
            {
                return Result.Fail<StaffInviteResultDto>(AppError.Forbidden(
                    "staff.assign_roles_required",
                    "You do not have permission to assign roles when inviting staff."));
            }

            var rolesToAssign = await dbContext.Roles
                .AsNoTracking()
                .Where(r => distinctRoleIds.Contains(r.Id))
                .Select(r => new { r.Id, r.Name, r.IsSystem })
                .ToListAsync(cancellationToken);

            if (rolesToAssign.Count != distinctRoleIds.Length)
            {
                return Result.Fail<StaffInviteResultDto>(AppError.Validation(
                    "One or more specified roles do not exist."));
            }

            if (rolesToAssign.Any(r => r.IsSystem)
                && !await StaffSecurityGuard.IsActiveSystemOwnerAsync(dbContext, actorUserId, cancellationToken))
            {
                return Result.Fail<StaffInviteResultDto>(AppError.Forbidden(
                    "roles.owner_required",
                    "Only an active system Owner can assign system roles."));
            }

            roleNamesToAssign = rolesToAssign
                .Select(r => r.Name)
                .Where(n => !string.IsNullOrWhiteSpace(n))
                .Select(n => n!)
                .ToArray();
        }

        DateTimeOffset now = clock.UtcNow;
        DateTimeOffset expiresAtUtc = now.Add(InviteLifetime);
        (string rawToken, string tokenHash) = ActionTokenCrypto.GenerateTokenPair();

        AppUser staffUser = new()
        {
            Id = Guid.CreateVersion7(),
            UserName = email,
            Email = email,
            FullName = request.FullName.Trim(),
            UserType = UserType.Staff,
            IsActive = false,
            CreatedAtUtc = now,
            CreatedBy = actorUserId
        };

        Result<StaffInviteResultDto> txResult;
        try
        {
            txResult = await transactionRunner.ExecuteAsync(async ct =>
            {
                IdentityResult createResult = await userManager.CreateAsync(staffUser);
                if (!createResult.Succeeded)
                {
                    return Result.Fail<StaffInviteResultDto>(AppError.Validation(
                        "Staff creation failed.",
                        new Dictionary<string, string[]>
                        {
                            [string.Empty] = createResult.Errors.Select(e => e.Description).ToArray()
                        }));
                }

                foreach (string roleName in roleNamesToAssign)
                {
                    IdentityResult roleResult = await userManager.AddToRoleAsync(staffUser, roleName);
                    if (!roleResult.Succeeded)
                    {
                        throw new InvalidOperationException(string.Join("; ", roleResult.Errors.Select(e => e.Description)));
                    }
                }

                dbContext.UserActionTokens.Add(new UserActionToken
                {
                    Id = Guid.CreateVersion7(),
                    UserId = staffUser.Id,
                    Purpose = TokenPurpose.StaffInvite,
                    TokenHash = tokenHash,
                    ExpiresAtUtc = expiresAtUtc,
                    CreatedAtUtc = now,
                    CreatedBy = actorUserId,
                    CreatedIp = requestContext.ClientIp
                });

                await dbContext.SaveChangesAsync(ct);

                return Result.Ok(new StaffInviteResultDto(staffUser.Id, email, expiresAtUtc));
            }, cancellationToken);
        }
        catch (DbUpdateException ex) when (PostgresExceptionHelper.IsUniqueViolation(ex))
        {
            return Result.Fail<StaffInviteResultDto>(AppError.Conflict(
                "staff.email_exists",
                "A user with this email already exists."));
        }

        if (txResult.IsFailure)
        {
            return txResult;
        }

        string acceptLink = publicUrlBuilder.Build($"/staff/accept-invite?token={Uri.EscapeDataString(rawToken)}");
        try
        {
            await emailSender.SendAsync(
                EmailTemplateBuilder.BuildActionEmail(
                    toEmail: email,
                    subject: "TavoSoft Staff Invitation",
                    greeting: $"Hello {staffUser.FullName},",
                    introLine: "You have been invited to join TavoSoft as a staff member. Click the button below to set your password and activate your account.",
                    actionLabel: "Accept Invitation & Set Password",
                    actionUrl: acceptLink,
                    expiryNote: "This invitation link expires in 24 hours and can only be used once.",
                    manualToken: rawToken),
                cancellationToken);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            await auditWriter.WriteAsync(
                action: "staff.invite.email_failed",
                entityType: "User",
                entityId: staffUser.Id.ToString(),
                summary: $"Created pending staff account for {email}, but SMTP invitation delivery failed.",
                overrideActorUserId: actorUserId,
                cancellationToken: CancellationToken.None);

            return Result.Fail<StaffInviteResultDto>(AppError.Unexpected(
                "email.delivery_failed",
                "Staff account created, but invitation email failed to send. Check SMTP settings and use Resend Invite."));
        }

        await auditWriter.WriteAsync(
            action: "staff.invited",
            entityType: "User",
            entityId: staffUser.Id.ToString(),
            summary: $"Invited staff account for {email}.",
            overrideActorUserId: actorUserId,
            cancellationToken: cancellationToken);

        return txResult;
    }
}
