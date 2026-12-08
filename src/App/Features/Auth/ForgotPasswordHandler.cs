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
using TavoSoft.Contracts.Features.Auth;

namespace TavoSoft.App.Features.Auth;

/// <summary>
/// Creates a single-use SHA-256 hashed password reset token (30 min TTL) and delivers it solely via IEmailSender.
/// Always returns generic Result.Ok() so callers can never enumerate registered emails.
/// </summary>
public sealed class ForgotPasswordHandler(
    AppDbContext dbContext,
    UserManager<AppUser> userManager,
    IPasswordHasher<AppUser> passwordHasher,
    TransactionRunner transactionRunner,
    IEmailSender emailSender,
    IPublicUrlBuilder publicUrlBuilder,
    IRequestContext requestContext,
    IAuditWriter auditWriter,
    IClock clock)
{
    public static readonly TimeSpan ResetTokenLifetime = TimeSpan.FromMinutes(30);
    private static readonly AppUser DummyUser = new() { Id = Guid.Empty, Email = "dummy@example.invalid" };
    private static readonly string DummyWorkHash =
        new PasswordHasher<AppUser>().HashPassword(DummyUser, "TavoSoftDummyResetWork!1");

    public async Task<Result> HandleAsync(
        ForgotPasswordRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        IReadOnlyDictionary<string, string[]> errors = DtoValidator.Validate(request);
        if (errors.Count > 0)
        {
            return Result.Fail(AppError.Validation(errors));
        }

        string email = request.Email.Trim();
        AppUser? user = await userManager.FindByEmailAsync(email);
        if (user is null || !user.IsActive)
        {
            // Equalize timing side-channel for unknown/inactive accounts.
            _ = ActionTokenCrypto.GenerateTokenPair();
            _ = passwordHasher.VerifyHashedPassword(DummyUser, DummyWorkHash, "TavoSoftDummyResetProbe!1");
            return Result.Ok();
        }

        DateTimeOffset now = clock.UtcNow;
        (string rawToken, string tokenHash) = ActionTokenCrypto.GenerateTokenPair();

        await transactionRunner.ExecuteAsync(async ct =>
        {
            await dbContext.UserActionTokens
                .Where(t => t.UserId == user.Id && t.Purpose == TokenPurpose.PasswordReset && t.UsedAtUtc == null)
                .ExecuteUpdateAsync(s => s.SetProperty(t => t.UsedAtUtc, now), ct);

            dbContext.UserActionTokens.Add(new UserActionToken
            {
                Id = Guid.CreateVersion7(),
                UserId = user.Id,
                Purpose = TokenPurpose.PasswordReset,
                TokenHash = tokenHash,
                ExpiresAtUtc = now.Add(ResetTokenLifetime),
                CreatedAtUtc = now,
                CreatedBy = requestContext.UserId,
                CreatedIp = requestContext.ClientIp
            });

            await dbContext.SaveChangesAsync(ct);
            return true;
        }, cancellationToken);

        string resetLink = publicUrlBuilder.Build($"/reset-password?token={Uri.EscapeDataString(rawToken)}");
        bool emailDelivered = true;
        try
        {
            await emailSender.SendAsync(
                EmailTemplateBuilder.BuildActionEmail(
                    toEmail: user.Email ?? email,
                    subject: "Password Reset Request",
                    greeting: $"Hello {user.FullName},",
                    introLine: "We received a request to reset the password for your TavoSoft account. Click the button below to choose a new password.",
                    actionLabel: "Reset Password",
                    actionUrl: resetLink,
                    expiryNote: "This reset link expires in 30 minutes and can only be used once.",
                    manualToken: rawToken,
                    securityFooter: "If you did not request a password reset, you can safely ignore this email. Your existing password remains unchanged."),
                cancellationToken);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            emailDelivered = false;
            await dbContext.UserActionTokens
                .Where(t => t.TokenHash == tokenHash && t.Purpose == TokenPurpose.PasswordReset && t.UsedAtUtc == null)
                .ExecuteUpdateAsync(s => s.SetProperty(t => t.UsedAtUtc, clock.UtcNow), CancellationToken.None);
        }

        await auditWriter.WriteAsync(
            action: emailDelivered ? "auth.password.reset_requested" : "auth.password.reset_email_failed",
            entityType: "User",
            entityId: user.Id.ToString(),
            summary: emailDelivered
                ? "Single-use password reset token issued and emailed."
                : "Password reset requested, but SMTP delivery failed; undelivered token revoked.",
            overrideActorUserId: user.Id,
            actorType: user.UserType.ToString(),
            cancellationToken: CancellationToken.None);

        return Result.Ok();
    }
}
