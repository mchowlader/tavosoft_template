using System.Collections.Concurrent;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using TavoSoft.App.Data;
using TavoSoft.App.Data.Entities;

namespace TavoSoft.App.Common.Security;

/// <summary>
/// Resolves and caches effective permissions per Staff user using versioned keys
/// so role or permission edits take effect immediately across all active sessions.
/// </summary>
public sealed class PermissionService(
    IServiceScopeFactory scopeFactory,
    IMemoryCache cache) : IPermissionService
{
    private static readonly IReadOnlySet<string> EmptyPermissions =
        new HashSet<string>(StringComparer.Ordinal);

    private long _globalEpoch;
    private readonly ConcurrentDictionary<Guid, long> _userEpochs = new();

    public async Task<IReadOnlySet<string>> GetEffectivePermissionsAsync(
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        if (userId == Guid.Empty)
        {
            return EmptyPermissions;
        }

        string cacheKey = BuildCacheKey(userId);
        if (cache.TryGetValue(cacheKey, out IReadOnlySet<string>? cached) && cached is not null)
        {
            return cached;
        }

        await using AsyncServiceScope scope = scopeFactory.CreateAsyncScope();
        AppDbContext db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var userState = await db.Users
            .AsNoTracking()
            .Where(u => u.Id == userId)
            .Select(u => new { u.UserType, u.IsActive })
            .FirstOrDefaultAsync(cancellationToken);

        if (userState is null || !userState.IsActive || userState.UserType != UserType.Staff)
        {
            return EmptyPermissions;
        }

        // System Owner role always receives all registered permissions even before a manual re-sync.
        bool isSystemOwner = await db.UserRoles
            .AsNoTracking()
            .Where(ur => ur.UserId == userId)
            .Join(
                db.Roles.AsNoTracking(),
                ur => ur.RoleId,
                r => r.Id,
                (_, r) => r.IsSystem)
            .AnyAsync(isSystem => isSystem, cancellationToken);

        List<string> codes = isSystemOwner
            ? await db.Permissions
                .AsNoTracking()
                .Select(p => p.Code)
                .ToListAsync(cancellationToken)
            : await db.UserRoles
                .AsNoTracking()
                .Where(ur => ur.UserId == userId)
                .Join(
                    db.RolePermissions.AsNoTracking(),
                    ur => ur.RoleId,
                    rp => rp.RoleId,
                    (_, rp) => rp.PermissionCode)
                .Distinct()
                .ToListAsync(cancellationToken);

        HashSet<string> set = codes.ToHashSet(StringComparer.Ordinal);

        // Re-check epoch before storing to avoid writing stale data if invalidated concurrently.
        string postQueryKey = BuildCacheKey(userId);
        if (string.Equals(cacheKey, postQueryKey, StringComparison.Ordinal))
        {
            cache.Set(postQueryKey, (IReadOnlySet<string>)set, TimeSpan.FromMinutes(10));
        }

        return set;
    }

    public async Task<bool> HasPermissionAsync(
        Guid userId,
        string permissionCode,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(permissionCode))
        {
            return false;
        }

        IReadOnlySet<string> effective = await GetEffectivePermissionsAsync(userId, cancellationToken);
        return effective.Contains(permissionCode);
    }

    public void InvalidateUser(Guid userId) =>
        _userEpochs.AddOrUpdate(userId, 1L, static (_, current) => current + 1L);

    public void InvalidateAll() => Interlocked.Increment(ref _globalEpoch);

    private string BuildCacheKey(Guid userId)
    {
        long globalEpoch = Interlocked.Read(ref _globalEpoch);
        long userEpoch = _userEpochs.GetValueOrDefault(userId);
        return $"perm:v{globalEpoch}:{userEpoch}:{userId:N}";
    }
}
