using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;
using TavoSoft.App.Common.Request;
using TavoSoft.App.Common.Time;
using TavoSoft.App.Data.Entities;

namespace TavoSoft.App.Data.Interceptors;

/// <summary>
/// Automatically stamps created_by/created_at_utc/updated_by/updated_at_utc on IAuditableEntity
/// and converts physical deletes on ISoftDeletable entities into soft deletes without dirtying unrelated columns.
/// </summary>
public sealed class AuditableEntitySaveChangesInterceptor(
    IRequestContext requestContext,
    IClock clock) : SaveChangesInterceptor
{
    public override InterceptionResult<int> SavingChanges(
        DbContextEventData eventData,
        InterceptionResult<int> result)
    {
        if (eventData.Context is not null)
        {
            ApplyAuditAndSoftDelete(eventData.Context.ChangeTracker, requestContext.UserId, clock.UtcNow);
        }

        return base.SavingChanges(eventData, result);
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        if (eventData.Context is not null)
        {
            ApplyAuditAndSoftDelete(eventData.Context.ChangeTracker, requestContext.UserId, clock.UtcNow);
        }

        return base.SavingChangesAsync(eventData, result, cancellationToken);
    }

    public static void ApplyAuditAndSoftDelete(ChangeTracker changeTracker, Guid? actorUserId, DateTimeOffset utcNow)
    {
        ArgumentNullException.ThrowIfNull(changeTracker);

        foreach (EntityEntry entry in changeTracker.Entries())
        {
            if (entry.State == EntityState.Deleted && entry.Entity is ISoftDeletable softDeletable)
            {
                // Restore original values and reset to Unchanged first so soft-deletes never overwrite non-audit columns.
                entry.CurrentValues.SetValues(entry.OriginalValues);
                entry.State = EntityState.Unchanged;

                foreach (ReferenceEntry reference in entry.References)
                {
                    if (reference.TargetEntry is { State: EntityState.Deleted } ownedEntry
                        && ownedEntry.Metadata.IsOwned())
                    {
                        ownedEntry.State = EntityState.Unchanged;
                    }
                }

                softDeletable.IsDeleted = true;
                softDeletable.DeletedAtUtc = utcNow;
                softDeletable.DeletedBy = actorUserId;

                entry.Property(nameof(ISoftDeletable.IsDeleted)).IsModified = true;
                entry.Property(nameof(ISoftDeletable.DeletedAtUtc)).IsModified = true;
                entry.Property(nameof(ISoftDeletable.DeletedBy)).IsModified = true;

                if (entry.Entity is IAuditableEntity softDeletedAuditable)
                {
                    softDeletedAuditable.UpdatedAtUtc = utcNow;
                    softDeletedAuditable.UpdatedBy = actorUserId;
                    entry.Property(nameof(IAuditableEntity.UpdatedAtUtc)).IsModified = true;
                    entry.Property(nameof(IAuditableEntity.UpdatedBy)).IsModified = true;
                }

                continue;
            }

            if (entry.Entity is not IAuditableEntity auditable)
            {
                continue;
            }

            if (entry.State == EntityState.Added)
            {
                auditable.CreatedAtUtc = utcNow;
                auditable.CreatedBy = actorUserId;
                auditable.UpdatedAtUtc = null;
                auditable.UpdatedBy = null;
            }
            else if (entry.State == EntityState.Modified)
            {
                // Preserve original creation audit trail on updates.
                entry.Property(nameof(IAuditableEntity.CreatedAtUtc)).IsModified = false;
                entry.Property(nameof(IAuditableEntity.CreatedBy)).IsModified = false;
                auditable.UpdatedAtUtc = utcNow;
                auditable.UpdatedBy = actorUserId;
            }
        }
    }
}
