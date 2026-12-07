using Microsoft.EntityFrameworkCore;
using TavoSoft.App.Data;
using TavoSoft.App.Data.Entities;
using TavoSoft.App.Data.Interceptors;
using Xunit;

namespace TavoSoft.Tests.Unit;

public sealed class AuditableAndSoftDeleteInterceptorTests
{
    private sealed class TestEntity : IAuditableEntity, ISoftDeletable
    {
        public Guid Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public Guid? CreatedBy { get; set; }
        public DateTimeOffset CreatedAtUtc { get; set; }
        public Guid? UpdatedBy { get; set; }
        public DateTimeOffset? UpdatedAtUtc { get; set; }
        public bool IsDeleted { get; set; }
        public DateTimeOffset? DeletedAtUtc { get; set; }
        public Guid? DeletedBy { get; set; }
    }

    private sealed class TestTrackingDbContext : DbContext
    {
        public DbSet<TestEntity> Entities => Set<TestEntity>();

        protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder) =>
            optionsBuilder.UseNpgsql("Host=127.0.0.1;Database=unused_tracking_only");

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);
            AppDbContext.ApplySoftDeleteQueryFilters(modelBuilder);
        }
    }

    [Fact]
    public void ApplyAuditAndSoftDelete_StampsCreatedUpdatedAndSoftDeleteWithoutDirtyingUnrelatedColumns()
    {
        Guid creatorId = Guid.CreateVersion7();
        Guid editorId = Guid.CreateVersion7();
        Guid deleterId = Guid.CreateVersion7();
        DateTimeOffset t1 = new(2026, 12, 6, 10, 0, 0, TimeSpan.Zero);
        DateTimeOffset t2 = t1.AddMinutes(5);
        DateTimeOffset t3 = t1.AddMinutes(10);

        using TestTrackingDbContext ctx = new();

        TestEntity entity = new() { Id = Guid.CreateVersion7(), Name = "Initial" };
        ctx.Entities.Add(entity);

        AuditableEntitySaveChangesInterceptor.ApplyAuditAndSoftDelete(ctx.ChangeTracker, creatorId, t1);
        Assert.Equal(creatorId, entity.CreatedBy);
        Assert.Equal(t1, entity.CreatedAtUtc);
        Assert.Null(entity.UpdatedBy);
        Assert.Null(entity.UpdatedAtUtc);

        ctx.Entry(entity).State = EntityState.Unchanged;
        entity.Name = "Edited";
        ctx.Entry(entity).State = EntityState.Modified;

        AuditableEntitySaveChangesInterceptor.ApplyAuditAndSoftDelete(ctx.ChangeTracker, editorId, t2);
        Assert.Equal(creatorId, entity.CreatedBy);
        Assert.Equal(t1, entity.CreatedAtUtc);
        Assert.False(ctx.Entry(entity).Property(e => e.CreatedBy).IsModified);
        Assert.False(ctx.Entry(entity).Property(e => e.CreatedAtUtc).IsModified);
        Assert.Equal(editorId, entity.UpdatedBy);
        Assert.Equal(t2, entity.UpdatedAtUtc);

        // Regression test (#12): stub soft-delete must NOT mark unrelated Name column as modified.
        ctx.Entry(entity).State = EntityState.Deleted;
        AuditableEntitySaveChangesInterceptor.ApplyAuditAndSoftDelete(ctx.ChangeTracker, deleterId, t3);

        Assert.Equal(EntityState.Modified, ctx.Entry(entity).State);
        Assert.True(entity.IsDeleted);
        Assert.Equal(deleterId, entity.DeletedBy);
        Assert.Equal(t3, entity.DeletedAtUtc);
        Assert.Equal(deleterId, entity.UpdatedBy);
        Assert.Equal(t3, entity.UpdatedAtUtc);
        Assert.False(ctx.Entry(entity).Property(e => e.Name).IsModified);
        Assert.False(ctx.Entry(entity).Property(e => e.CreatedBy).IsModified);
        Assert.False(ctx.Entry(entity).Property(e => e.CreatedAtUtc).IsModified);
        Assert.True(ctx.Entry(entity).Property(e => e.IsDeleted).IsModified);
    }

    [Fact]
    public void AppDbContext_AppliesGlobalSoftDeleteQueryFilterToISoftDeletableEntities()
    {
        using TestTrackingDbContext ctx = new();
        Microsoft.EntityFrameworkCore.Metadata.IEntityType? entityType = ctx.Model.FindEntityType(typeof(TestEntity));

        Assert.NotNull(entityType);
        Assert.NotEmpty(entityType.GetDeclaredQueryFilters());
    }
}
