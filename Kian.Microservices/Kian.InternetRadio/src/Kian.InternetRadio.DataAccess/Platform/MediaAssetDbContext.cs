using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.DataAccess.Platform;

public sealed class MediaAssetDbContext(DbContextOptions<MediaAssetDbContext> options) : DbContext(options)
{
    public DbSet<MediaAsset> Assets => Set<MediaAsset>();
    public DbSet<MediaOutbox> Outbox => Set<MediaOutbox>();

    protected override void OnModelCreating(ModelBuilder model)
    {
        model.Entity<MediaAsset>(e =>
        {
            e.ToTable("MediaAsset"); e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.TenantId, x.ContentId });
            e.Property(x => x.Name).HasMaxLength(255);
            e.Property(x => x.ContentType).HasMaxLength(100);
            e.Property(x => x.Status).HasMaxLength(20);
            e.Property(x => x.StorageKey).HasMaxLength(500);
            e.Property(x => x.RowVersion).IsRowVersion();
        });
        model.Entity<MediaOutbox>(e =>
        {
            e.ToTable("MediaOutbox"); e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.PublishedUtc, x.NextAttemptUtc });
            e.Property(x => x.Type).HasMaxLength(100);
        });
    }
}
