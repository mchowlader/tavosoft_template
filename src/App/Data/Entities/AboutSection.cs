namespace TavoSoft.App.Data.Entities;

public sealed class AboutSection : IAuditableEntity, ISoftDeletable
{
    public Guid Id { get; set; }
    public string Title { get; set; } = string.Empty;
    public string? Badge { get; set; }
    public string Body { get; set; } = string.Empty;
    public string? ImagePath { get; set; }
    public string ImageAlignment { get; set; } = "Right";
    public int DisplayOrder { get; set; }
    public bool IsActive { get; set; } = true;

    // Optimistic concurrency token backed by PostgreSQL system column 'xmin'.
    public uint RowVersion { get; set; }

    public Guid? CreatedBy { get; set; }
    public DateTimeOffset CreatedAtUtc { get; set; }
    public Guid? UpdatedBy { get; set; }
    public DateTimeOffset? UpdatedAtUtc { get; set; }

    public bool IsDeleted { get; set; }
    public DateTimeOffset? DeletedAtUtc { get; set; }
    public Guid? DeletedBy { get; set; }
}
