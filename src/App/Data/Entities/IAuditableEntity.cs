namespace TavoSoft.App.Data.Entities;

/// <summary>
/// Mandatory audit metadata contract for every domain, configuration, and business table.
/// Populated automatically by AuditableEntitySaveChangesInterceptor.
/// </summary>
public interface IAuditableEntity
{
    Guid? CreatedBy { get; set; }
    DateTimeOffset CreatedAtUtc { get; set; }
    Guid? UpdatedBy { get; set; }
    DateTimeOffset? UpdatedAtUtc { get; set; }
}
