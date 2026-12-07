using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using TavoSoft.App.Common.Request;
using TavoSoft.App.Common.Results;
using TavoSoft.App.Common.Security;
using TavoSoft.App.Common.Time;
using TavoSoft.App.Data;
using TavoSoft.App.Data.Entities;
using TavoSoft.App.Features.Audit;
using TavoSoft.Contracts.Common.Validation;
using TavoSoft.Contracts.Features.Roles;

namespace TavoSoft.App.Features.Roles;

public sealed class CreateRoleHandler(
    AppDbContext dbContext,
    RoleManager<AppRole> roleManager,
    PermissionRegistry permissionRegistry,
    PermissionSyncService permissionSyncService,
    TransactionRunner transactionRunner,
    IRequestContext requestContext,
    IAuditWriter auditWriter,
    IClock clock)
{
    public async Task<Result<Guid>> HandleAsync(
        CreateRoleRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        IReadOnlyDictionary<string, string[]> errors = DtoValidator.Validate(request);
        if (errors.Count > 0)
        {
            return Result.Fail<Guid>(AppError.Validation(errors));
        }

        string roleName = request.Name.Trim();
        IReadOnlyList<string> rawPermissionCodes = request.PermissionCodes ?? [];
        string[] permissionCodes = rawPermissionCodes
            .Where(c => !string.IsNullOrWhiteSpace(c))
            .Select(c => c.Trim())
            .Distinct(StringComparer.Ordinal)
            .ToArray();

        string[] invalidCodes = permissionCodes.Where(c => !permissionRegistry.IsValid(c)).ToArray();
        if (invalidCodes.Length > 0)
        {
            return Result.Fail<Guid>(AppError.Validation(
                $"Unknown permission code(s): {string.Join(", ", invalidCodes)}"));
        }

        if (await roleManager.RoleExistsAsync(roleName))
        {
            return Result.Fail<Guid>(AppError.Conflict("roles.name_exists", "A role with this name already exists."));
        }

        await permissionSyncService.SyncAsync(cancellationToken);

        AppRole role = new()
        {
            Id = Guid.CreateVersion7(),
            Name = roleName,
            Description = string.IsNullOrWhiteSpace(request.Description) ? null : request.Description.Trim(),
            IsSystem = false,
            CreatedAtUtc = clock.UtcNow,
            CreatedBy = requestContext.UserId
        };

        Result<Guid> txResult;
        try
        {
            txResult = await transactionRunner.ExecuteAsync(async ct =>
            {
                IdentityResult createResult = await roleManager.CreateAsync(role);
                if (!createResult.Succeeded)
                {
                    return Result.Fail<Guid>(AppError.Validation(
                        "Role creation failed.",
                        new Dictionary<string, string[]>
                        {
                            [nameof(request.Name)] = createResult.Errors.Select(e => e.Description).ToArray()
                        }));
                }

                foreach (string code in permissionCodes)
                {
                    dbContext.RolePermissions.Add(new RolePermission
                    {
                        RoleId = role.Id,
                        PermissionCode = code
                    });
                }

                await dbContext.SaveChangesAsync(ct);
                return Result.Ok(role.Id);
            }, cancellationToken);
        }
        catch (DbUpdateException ex) when (PostgresExceptionHelper.IsUniqueViolation(ex))
        {
            return Result.Fail<Guid>(AppError.Conflict("roles.name_exists", "A role with this name already exists."));
        }

        if (txResult.IsFailure)
        {
            return txResult;
        }

        await auditWriter.WriteAsync(
            action: "roles.created",
            entityType: "Role",
            entityId: role.Id.ToString(),
            summary: $"Created role '{roleName}' with {permissionCodes.Length} permission(s).",
            cancellationToken: cancellationToken);

        return txResult;
    }
}

public sealed class UpdateRoleHandler(
    RoleManager<AppRole> roleManager,
    IRequestContext requestContext,
    IPermissionService permissionService,
    IAuditWriter auditWriter,
    IClock clock)
{
    public async Task<Result> HandleAsync(
        UpdateRoleRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        IReadOnlyDictionary<string, string[]> errors = DtoValidator.Validate(request);
        if (errors.Count > 0)
        {
            return Result.Fail(AppError.Validation(errors));
        }

        AppRole? role = await roleManager.FindByIdAsync(request.RoleId.ToString());
        if (role is null)
        {
            return Result.Fail(AppError.NotFound("roles.not_found", "Role not found."));
        }

        if (role.IsSystem)
        {
            return Result.Fail(AppError.Forbidden("roles.system_protected", "System Owner role cannot be modified."));
        }

        string newName = request.Name.Trim();
        AppRole? duplicate = await roleManager.FindByNameAsync(newName);
        if (duplicate is not null && duplicate.Id != role.Id)
        {
            return Result.Fail(AppError.Conflict("roles.name_exists", "A role with this name already exists."));
        }

        role.Name = newName;
        role.Description = string.IsNullOrWhiteSpace(request.Description) ? null : request.Description.Trim();
        role.UpdatedAtUtc = clock.UtcNow;
        role.UpdatedBy = requestContext.UserId;

        IdentityResult updateResult;
        try
        {
            updateResult = await roleManager.UpdateAsync(role);
        }
        catch (DbUpdateException ex) when (PostgresExceptionHelper.IsUniqueViolation(ex))
        {
            return Result.Fail(AppError.Conflict("roles.name_exists", "A role with this name already exists."));
        }

        if (!updateResult.Succeeded)
        {
            return Result.Fail(AppError.Validation(
                "Role update failed.",
                new Dictionary<string, string[]>
                {
                    [nameof(request.Name)] = updateResult.Errors.Select(e => e.Description).ToArray()
                }));
        }

        permissionService.InvalidateAll();

        await auditWriter.WriteAsync(
            action: "roles.updated",
            entityType: "Role",
            entityId: role.Id.ToString(),
            summary: $"Updated role '{newName}'.",
            cancellationToken: cancellationToken);

        return Result.Ok();
    }
}

public sealed class DeleteRoleHandler(
    AppDbContext dbContext,
    RoleManager<AppRole> roleManager,
    TransactionRunner transactionRunner,
    IPermissionService permissionService,
    IAuditWriter auditWriter)
{
    public async Task<Result> HandleAsync(
        Guid roleId,
        CancellationToken cancellationToken = default)
    {
        if (roleId == Guid.Empty)
        {
            return Result.Fail(AppError.Validation("Role id is required."));
        }

        Result<string?> txResult = await transactionRunner.ExecuteAsync(async ct =>
        {
            await dbContext.Database.ExecuteSqlInterpolatedAsync(
                $"SELECT 1 FROM roles WHERE id = {roleId} FOR UPDATE",
                ct);

            AppRole? role = await roleManager.FindByIdAsync(roleId.ToString());
            if (role is null)
            {
                return Result.Fail<string?>(AppError.NotFound("roles.not_found", "Role not found."));
            }

            if (role.IsSystem)
            {
                return Result.Fail<string?>(AppError.Forbidden("roles.system_protected", "System Owner role cannot be deleted."));
            }

            bool hasAssignedUsers = await dbContext.UserRoles
                .AsNoTracking()
                .AnyAsync(ur => ur.RoleId == role.Id, ct);

            if (hasAssignedUsers)
            {
                return Result.Fail<string?>(AppError.Conflict(
                    "roles.in_use",
                    "Cannot delete a role while staff users are assigned to it."));
            }

            IdentityResult deleteResult = await roleManager.DeleteAsync(role);
            if (!deleteResult.Succeeded)
            {
                return Result.Fail<string?>(AppError.Unexpected("roles.delete_failed", "Failed to delete role."));
            }

            return Result.Ok(role.Name);
        }, cancellationToken);

        if (txResult.IsFailure)
        {
            return txResult;
        }

        permissionService.InvalidateAll();

        await auditWriter.WriteAsync(
            action: "roles.deleted",
            entityType: "Role",
            entityId: roleId.ToString(),
            summary: $"Deleted role '{txResult.Value}'.",
            cancellationToken: cancellationToken);

        return Result.Ok();
    }
}

public sealed class SetRolePermissionsHandler(
    AppDbContext dbContext,
    RoleManager<AppRole> roleManager,
    PermissionRegistry permissionRegistry,
    PermissionSyncService permissionSyncService,
    TransactionRunner transactionRunner,
    IPermissionService permissionService,
    IAuditWriter auditWriter)
{
    public async Task<Result> HandleAsync(
        SetRolePermissionsRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        IReadOnlyDictionary<string, string[]> errors = DtoValidator.Validate(request);
        if (errors.Count > 0)
        {
            return Result.Fail(AppError.Validation(errors));
        }

        AppRole? role = await roleManager.FindByIdAsync(request.RoleId.ToString());
        if (role is null)
        {
            return Result.Fail(AppError.NotFound("roles.not_found", "Role not found."));
        }

        if (role.IsSystem)
        {
            return Result.Fail(AppError.Forbidden("roles.system_protected", "System Owner role permissions cannot be altered."));
        }

        IReadOnlyList<string> rawCodes = request.PermissionCodes ?? [];
        string[] permissionCodes = rawCodes
            .Where(c => !string.IsNullOrWhiteSpace(c))
            .Select(c => c.Trim())
            .Distinct(StringComparer.Ordinal)
            .ToArray();

        string[] invalidCodes = permissionCodes.Where(c => !permissionRegistry.IsValid(c)).ToArray();
        if (invalidCodes.Length > 0)
        {
            return Result.Fail(AppError.Validation(
                $"Unknown permission code(s): {string.Join(", ", invalidCodes)}"));
        }

        await permissionSyncService.SyncAsync(cancellationToken);

        await transactionRunner.ExecuteAsync(async ct =>
        {
            List<RolePermission> current = await dbContext.RolePermissions
                .Where(rp => rp.RoleId == role.Id)
                .ToListAsync(ct);

            dbContext.RolePermissions.RemoveRange(current);

            foreach (string code in permissionCodes)
            {
                dbContext.RolePermissions.Add(new RolePermission
                {
                    RoleId = role.Id,
                    PermissionCode = code
                });
            }

            await dbContext.SaveChangesAsync(ct);
            return true;
        }, cancellationToken);

        permissionService.InvalidateAll();

        await auditWriter.WriteAsync(
            action: "roles.permissions.updated",
            entityType: "Role",
            entityId: role.Id.ToString(),
            summary: $"Updated permissions for role '{role.Name}' ({permissionCodes.Length} permission(s)).",
            cancellationToken: cancellationToken);

        return Result.Ok();
    }
}

public sealed class UpdateRoleWithPermissionsHandler(
    AppDbContext dbContext,
    RoleManager<AppRole> roleManager,
    PermissionRegistry permissionRegistry,
    PermissionSyncService permissionSyncService,
    TransactionRunner transactionRunner,
    IRequestContext requestContext,
    IPermissionService permissionService,
    IAuditWriter auditWriter,
    IClock clock)
{
    public async Task<Result> HandleAsync(
        UpdateRoleRequest roleRequest,
        SetRolePermissionsRequest permissionsRequest,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(roleRequest);
        ArgumentNullException.ThrowIfNull(permissionsRequest);

        if (roleRequest.RoleId != permissionsRequest.RoleId)
        {
            return Result.Fail(AppError.Validation("Role identifiers do not match."));
        }

        IReadOnlyDictionary<string, string[]> roleErrors = DtoValidator.Validate(roleRequest);
        if (roleErrors.Count > 0)
        {
            return Result.Fail(AppError.Validation(roleErrors));
        }

        IReadOnlyDictionary<string, string[]> permErrors = DtoValidator.Validate(permissionsRequest);
        if (permErrors.Count > 0)
        {
            return Result.Fail(AppError.Validation(permErrors));
        }

        IReadOnlyList<string> rawCodes = permissionsRequest.PermissionCodes ?? [];
        string[] permissionCodes = rawCodes
            .Where(c => !string.IsNullOrWhiteSpace(c))
            .Select(c => c.Trim())
            .Distinct(StringComparer.Ordinal)
            .ToArray();

        string[] invalidCodes = permissionCodes.Where(c => !permissionRegistry.IsValid(c)).ToArray();
        if (invalidCodes.Length > 0)
        {
            return Result.Fail(AppError.Validation(
                $"Unknown permission code(s): {string.Join(", ", invalidCodes)}"));
        }

        await permissionSyncService.SyncAsync(cancellationToken);

        string newName = roleRequest.Name.Trim();
        string? newDescription = string.IsNullOrWhiteSpace(roleRequest.Description)
            ? null
            : roleRequest.Description.Trim();

        Result txResult;
        try
        {
            txResult = await transactionRunner.ExecuteAsync(async ct =>
            {
                await dbContext.Database.ExecuteSqlInterpolatedAsync(
                    $"SELECT 1 FROM roles WHERE id = {roleRequest.RoleId} FOR UPDATE",
                    ct);

                AppRole? role = await roleManager.FindByIdAsync(roleRequest.RoleId.ToString());
                if (role is null)
                {
                    return Result.Fail(AppError.NotFound("roles.not_found", "Role not found."));
                }

                if (role.IsSystem)
                {
                    return Result.Fail(AppError.Forbidden("roles.system_protected", "System Owner role cannot be modified."));
                }

                AppRole? duplicate = await roleManager.FindByNameAsync(newName);
                if (duplicate is not null && duplicate.Id != role.Id)
                {
                    return Result.Fail(AppError.Conflict("roles.name_exists", "A role with this name already exists."));
                }

                role.Name = newName;
                role.Description = newDescription;
                role.UpdatedAtUtc = clock.UtcNow;
                role.UpdatedBy = requestContext.UserId;

                IdentityResult updateResult = await roleManager.UpdateAsync(role);
                if (!updateResult.Succeeded)
                {
                    return Result.Fail(AppError.Validation(
                        "Role update failed.",
                        new Dictionary<string, string[]>
                        {
                            [nameof(roleRequest.Name)] = updateResult.Errors.Select(e => e.Description).ToArray()
                        }));
                }

                List<RolePermission> current = await dbContext.RolePermissions
                    .Where(rp => rp.RoleId == role.Id)
                    .ToListAsync(ct);

                dbContext.RolePermissions.RemoveRange(current);

                foreach (string code in permissionCodes)
                {
                    dbContext.RolePermissions.Add(new RolePermission
                    {
                        RoleId = role.Id,
                        PermissionCode = code
                    });
                }

                await dbContext.SaveChangesAsync(ct);
                return Result.Ok();
            }, cancellationToken);
        }
        catch (DbUpdateException ex) when (PostgresExceptionHelper.IsUniqueViolation(ex))
        {
            return Result.Fail(AppError.Conflict("roles.name_exists", "A role with this name already exists."));
        }

        if (txResult.IsFailure)
        {
            return txResult;
        }

        permissionService.InvalidateAll();

        await auditWriter.WriteAsync(
            action: "roles.updated",
            entityType: "Role",
            entityId: roleRequest.RoleId.ToString(),
            summary: $"Updated role '{newName}' with {permissionCodes.Length} permission(s).",
            cancellationToken: cancellationToken);

        return Result.Ok();
    }
}
