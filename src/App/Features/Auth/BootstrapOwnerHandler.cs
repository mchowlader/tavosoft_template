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
/// One-time Owner creation when no Owner exists yet. Automatically locks permanently once an Owner exists.
/// </summary>
public sealed class BootstrapOwnerHandler(
    AppDbContext dbContext,
    UserManager<AppUser> userManager,
    RoleManager<AppRole> roleManager,
    PermissionSyncService permissionSyncService,
    TransactionRunner transactionRunner,
    IAuditWriter auditWriter,
    IClock clock)
{
    public async Task<Result<Guid>> HandleAsync(
        BootstrapOwnerRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        IReadOnlyDictionary<string, string[]> errors = DtoValidator.Validate(request);
        if (errors.Count > 0)
        {
            return Result.Fail<Guid>(AppError.Validation(errors));
        }

        await permissionSyncService.SyncAsync(cancellationToken);

        AppRole? ownerRole = await roleManager.Roles
            .AsNoTracking()
            .FirstOrDefaultAsync(r => r.IsSystem && r.Name == PermissionSyncService.OwnerRoleName, cancellationToken);

        if (ownerRole is null)
        {
            return Result.Fail<Guid>(AppError.Unexpected("owner.role_missing", "System Owner role is missing."));
        }

        bool ownerExists = await dbContext.UserRoles
            .AsNoTracking()
            .AnyAsync(ur => ur.RoleId == ownerRole.Id, cancellationToken);

        if (ownerExists)
        {
            return Result.Fail<Guid>(AppError.Conflict(
                "owner.already_exists",
                "Owner bootstrap has already been completed and is permanently disabled."));
        }

        string email = request.Email.Trim();
        AppUser user = new()
        {
            Id = Guid.CreateVersion7(),
            UserName = email,
            Email = email,
            EmailConfirmed = true,
            FullName = request.FullName.Trim(),
            UserType = UserType.Staff,
            IsActive = true,
            CreatedAtUtc = clock.UtcNow
        };

        Result<Guid> txResult;
        try
        {
            txResult = await transactionRunner.ExecuteAsync(async ct =>
            {
                // Lock the Owner role row to serialize concurrent bootstrap requests.
                await dbContext.Database.ExecuteSqlInterpolatedAsync(
                    $"SELECT 1 FROM roles WHERE id = {ownerRole.Id} FOR UPDATE",
                    ct);

                bool stillExists = await dbContext.UserRoles
                    .AsNoTracking()
                    .AnyAsync(ur => ur.RoleId == ownerRole.Id, ct);

                if (stillExists)
                {
                    return Result.Fail<Guid>(AppError.Conflict(
                        "owner.already_exists",
                        "Owner bootstrap has already been completed and is permanently disabled."));
                }

                IdentityResult createResult = await userManager.CreateAsync(user, request.Password);
                if (!createResult.Succeeded)
                {
                    return Result.Fail<Guid>(ToValidationError(createResult));
                }

                IdentityResult roleResult = await userManager.AddToRoleAsync(user, PermissionSyncService.OwnerRoleName);
                if (!roleResult.Succeeded)
                {
                    throw new InvalidOperationException(string.Join("; ", roleResult.Errors.Select(e => e.Description)));
                }

                return Result.Ok(user.Id);
            }, cancellationToken);
        }
        catch (DbUpdateException ex) when (PostgresExceptionHelper.IsUniqueViolation(ex))
        {
            return Result.Fail<Guid>(AppError.Conflict(
                "owner.already_exists",
                "Owner bootstrap has already been completed and is permanently disabled."));
        }

        if (txResult.IsFailure)
        {
            return txResult;
        }

        await auditWriter.WriteAsync(
            action: "owner.bootstrapped",
            entityType: "User",
            entityId: user.Id.ToString(),
            summary: "Initial system Owner account bootstrapped.",
            overrideActorUserId: user.Id,
            actorType: nameof(UserType.Staff),
            cancellationToken: cancellationToken);

        return txResult;
    }

    private static AppError ToValidationError(IdentityResult result)
    {
        string[] messages = result.Errors.Select(e => e.Description).ToArray();
        return AppError.Validation(
            "Validation failed.",
            new Dictionary<string, string[]> { [string.Empty] = messages });
    }
}
