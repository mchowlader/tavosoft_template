namespace TavoSoft.App.Data.Entities;

/// <summary>
/// Standard soft-delete contract enforced automatically via SaveChanges interceptor and EF Core global query filter.
/// </summary>
public interface ISoftDeletable
{
    bool IsDeleted { get; set; }
    DateTimeOffset? DeletedAtUtc { get; set; }
    Guid? DeletedBy { get; set; }
}
