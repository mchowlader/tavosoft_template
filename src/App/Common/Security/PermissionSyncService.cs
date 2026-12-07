using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using TavoSoft.App.Common.Options;
using TavoSoft.App.Common.Time;
using TavoSoft.App.Data;
using TavoSoft.App.Data.Entities;

namespace TavoSoft.App.Common.Security;

/// <summary>
/// Syncs code-declared permissions to PostgreSQL and guarantees the protected system Owner role exists with all permissions.
/// </summary>
public sealed class PermissionSyncService(
    AppDbContext dbContext,
    RoleManager<AppRole> roleManager,
    PermissionRegistry registry,
    IPermissionService permissionService,
    IClock clock)
{
    public const string OwnerRoleName = "Owner";

    public async Task SyncAsync(CancellationToken cancellationToken = default)
    {
        Dictionary<string, Permission> existingPermissions = await dbContext.Permissions
            .ToDictionaryAsync(p => p.Code, StringComparer.Ordinal, cancellationToken);

        foreach (PermissionDescriptor desc in registry.All)
        {
            if (existingPermissions.TryGetValue(desc.Code, out Permission? existing))
            {
                existing.Feature = desc.Feature;
                existing.Action = desc.Action;
                existing.Description = desc.Description;
            }
            else
            {
                dbContext.Permissions.Add(new Permission
                {
                    Code = desc.Code,
                    Feature = desc.Feature,
                    Action = desc.Action,
                    Description = desc.Description
                });
            }
        }

        await dbContext.SaveChangesAsync(cancellationToken);

        AppRole? ownerRole = await roleManager.Roles
            .FirstOrDefaultAsync(r => r.IsSystem && r.Name == OwnerRoleName, cancellationToken);

        if (ownerRole is null)
        {
            ownerRole = new AppRole
            {
                Id = Guid.CreateVersion7(),
                Name = OwnerRoleName,
                Description = "Protected system Owner role with all permissions.",
                IsSystem = true,
                CreatedAtUtc = clock.UtcNow
            };

            IdentityResult roleResult = await roleManager.CreateAsync(ownerRole);
            if (!roleResult.Succeeded)
            {
                string errors = string.Join("; ", roleResult.Errors.Select(e => e.Description));
                throw new InvalidOperationException($"Failed to seed Owner role: {errors}");
            }
        }

        HashSet<string> ownerPermissions = (await dbContext.RolePermissions
            .AsNoTracking()
            .Where(rp => rp.RoleId == ownerRole.Id)
            .Select(rp => rp.PermissionCode)
            .ToListAsync(cancellationToken))
            .ToHashSet(StringComparer.Ordinal);

        bool addedOwnerPerms = false;
        foreach (PermissionDescriptor desc in registry.All)
        {
            if (!ownerPermissions.Contains(desc.Code))
            {
                dbContext.RolePermissions.Add(new RolePermission
                {
                    RoleId = ownerRole.Id,
                    PermissionCode = desc.Code
                });
                addedOwnerPerms = true;
            }
        }

        if (addedOwnerPerms)
        {
            await dbContext.SaveChangesAsync(cancellationToken);
            permissionService.InvalidateAll();
        }
    }
}

public static class PermissionSyncStartupExtensions
{
    public static async Task SyncPermissionsAtStartupAsync(
        this WebApplication app,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(app);

        DatabaseOptions options = app.Services.GetRequiredService<IOptions<DatabaseOptions>>().Value;
        if (!options.SyncPermissionsOnStartup)
        {
            return;
        }

        await using AsyncServiceScope scope = app.Services.CreateAsyncScope();
        PermissionSyncService syncService = scope.ServiceProvider.GetRequiredService<PermissionSyncService>();
        await syncService.SyncAsync(cancellationToken);
    }
}
