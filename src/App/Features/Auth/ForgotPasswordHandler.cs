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

        await emailSender.SendAsync(
            new EmailMessage(
                user.Email ?? email,
                "Password Reset Request",
                $"Use this one-time reset token within 30 minutes: {rawToken}"),
            cancellationToken);

        await auditWriter.WriteAsync(
            action: "auth.password.reset_requested",
            entityType: "User",
            entityId: user.Id.ToString(),
            summary: "Single-use password reset token issued.",
            overrideActorUserId: user.Id,
            actorType: user.UserType.ToString(),
            cancellationToken: cancellationToken);

        return Result.Ok();
    }
}
