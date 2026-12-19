using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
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
/// Authenticates Staff or Customer with constant-time dummy hash protection, lockout, and audit logging.
/// UserType is NEVER read from LoginRequest; the caller specifies expectedUserType per route/flow.
/// </summary>
public sealed class AuthenticateUserHandler(
    AppDbContext dbContext,
    UserManager<AppUser> userManager,
    IPasswordHasher<AppUser> passwordHasher,
    IPermissionService permissionService,
    IAuditWriter auditWriter,
    IClock clock)
{
    private const string GenericInvalidCredentialsMessage = "Invalid email or password.";
    private static readonly AppUser DummyUser = new() { Id = Guid.Empty, Email = "dummy@example.invalid" };
    private static readonly string DummyPasswordHash =
        new PasswordHasher<AppUser>().HashPassword(DummyUser, "TavoSoftDummyPassword!99");

    public async Task<Result<AuthenticatedUserDto>> HandleAsync(
        LoginRequest request,
        UserType? expectedUserType = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        IReadOnlyDictionary<string, string[]> errors = DtoValidator.Validate(request);
        if (errors.Count > 0)
        {
            return Result.Fail<AuthenticatedUserDto>(AppError.Validation(errors));
        }

        string email = request.Email.Trim();
        AppUser? user = await userManager.FindByEmailAsync(email);

        // Perform constant-time dummy verification when account is absent, disabled, or wrong UserType.
        if (user is null
            || (expectedUserType.HasValue && user.UserType != expectedUserType.Value)
            || !user.IsActive)
        {
            _ = passwordHasher.VerifyHashedPassword(DummyUser, DummyPasswordHash, request.Password);

            await auditWriter.WriteAsync(
                action: "auth.login.failed",
                entityType: "User",
                entityId: user?.Id.ToString() ?? "unknown",
                summary: $"Failed {(expectedUserType?.ToString() ?? "Unified")} login attempt.",
                overrideActorUserId: user?.Id,
                actorType: user is not null ? user.UserType.ToString() : "Anonymous",
                cancellationToken: cancellationToken);

            return Result.Fail<AuthenticatedUserDto>(
                AppError.Unauthorized("auth.invalid_credentials", GenericInvalidCredentialsMessage));
        }

        if (await userManager.IsLockedOutAsync(user))
        {
            _ = passwordHasher.VerifyHashedPassword(DummyUser, DummyPasswordHash, request.Password);

            await auditWriter.WriteAsync(
                action: "auth.login.locked_out",
                entityType: "User",
                entityId: user.Id.ToString(),
                summary: "Login rejected because account is temporarily locked out.",
                overrideActorUserId: user.Id,
                actorType: user.UserType.ToString(),
                cancellationToken: cancellationToken);

            return Result.Fail<AuthenticatedUserDto>(
                AppError.Unauthorized("auth.invalid_credentials", GenericInvalidCredentialsMessage));
        }

        bool passwordValid = await userManager.CheckPasswordAsync(user, request.Password);
        if (!passwordValid)
        {
            await userManager.AccessFailedAsync(user);
            bool nowLockedOut = await userManager.IsLockedOutAsync(user);

            await auditWriter.WriteAsync(
                action: nowLockedOut ? "auth.lockout" : "auth.login.failed",
                entityType: "User",
                entityId: user.Id.ToString(),
                summary: nowLockedOut
                    ? "Account locked out after repeated failed login attempts."
                    : $"Failed {(expectedUserType?.ToString() ?? "Unified")} login attempt.",
                overrideActorUserId: user.Id,
                actorType: user.UserType.ToString(),
                cancellationToken: cancellationToken);

            return Result.Fail<AuthenticatedUserDto>(
                AppError.Unauthorized("auth.invalid_credentials", GenericInvalidCredentialsMessage));
        }

        await userManager.ResetAccessFailedCountAsync(user);

        DateTimeOffset loginTime = clock.UtcNow;
        await dbContext.Users
            .Where(u => u.Id == user.Id)
            .ExecuteUpdateAsync(s => s.SetProperty(u => u.LastLoginAtUtc, loginTime), cancellationToken);

        string[] permissions = user.UserType == UserType.Staff
            ? (await permissionService.GetEffectivePermissionsAsync(user.Id, cancellationToken))
                .OrderBy(p => p, StringComparer.Ordinal)
                .ToArray()
            : [];

        await auditWriter.WriteAsync(
            action: "auth.login.success",
            entityType: "User",
            entityId: user.Id.ToString(),
            summary: $"{user.UserType} signed in.",
            overrideActorUserId: user.Id,
            actorType: user.UserType.ToString(),
            cancellationToken: cancellationToken);

        return Result.Ok(new AuthenticatedUserDto(
            user.Id,
            user.FullName,
            user.Email ?? email,
            user.UserType.ToString(),
            permissions));
    }
}
