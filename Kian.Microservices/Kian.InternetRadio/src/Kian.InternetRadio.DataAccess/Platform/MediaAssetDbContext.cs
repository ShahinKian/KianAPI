using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.DataAccess.Platform;

public sealed class MediaAssetDbContext(DbContextOptions<MediaAssetDbContext> options) : DbContext(options)
{
    public DbSet<MediaColdTransition> ColdTransitions => Set<MediaColdTransition>();
    public DbSet<HlsColdRestore> HlsColdRestores => Set<HlsColdRestore>();
    public DbSet<MediaColdRestore> ColdRestores => Set<MediaColdRestore>();
    public DbSet<MediaVariantRelocation> VariantRelocations => Set<MediaVariantRelocation>();
    public DbSet<MediaReplicaDisposal> ReplicaDisposals => Set<MediaReplicaDisposal>();
    public DbSet<MediaRelocation> Relocations => Set<MediaRelocation>();
    public DbSet<MediaVariantDisposal> VariantDisposals => Set<MediaVariantDisposal>();
    public DbSet<MediaVariantReplica> VariantReplicas => Set<MediaVariantReplica>();
    public DbSet<MediaReplica> Replicas => Set<MediaReplica>();
    public DbSet<MediaRetentionPolicy> RetentionPolicies => Set<MediaRetentionPolicy>();
    public DbSet<TenantCdnRoute> CdnRoutes => Set<TenantCdnRoute>();
    public DbSet<TenantStorageRegion> StorageRegions => Set<TenantStorageRegion>();
    public DbSet<TenantStoragePlacement> StoragePlacements => Set<TenantStoragePlacement>();
    public DbSet<MediaStorageLocation> StorageLocations => Set<MediaStorageLocation>();
    public DbSet<MediaWatermarkPolicy> WatermarkPolicies => Set<MediaWatermarkPolicy>();
    public DbSet<MediaCaption> Captions => Set<MediaCaption>();
    public DbSet<MediaQuarantine> Quarantine => Set<MediaQuarantine>();
    public DbSet<MediaCover> Covers => Set<MediaCover>();
    public DbSet<MediaMultipartUpload> MultipartUploads => Set<MediaMultipartUpload>();
    public DbSet<MediaAsset> Assets => Set<MediaAsset>();
    public DbSet<MediaVariantTrack> VariantTracks => Set<MediaVariantTrack>();
    public DbSet<MediaVariant> Variants => Set<MediaVariant>();
    public DbSet<MediaOutbox> Outbox => Set<MediaOutbox>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<MediaColdTransition>(e =>
        {
            e.ToTable("MediaColdTransition"); e.HasKey(x=>x.Id);
            e.Property(x=>x.ObservationStatus).HasMaxLength(20);
            e.Property(x=>x.ObservationError).HasMaxLength(100);
            e.HasIndex(x=>new { x.Status,x.NextObservationUtc });
            e.Property(x=>x.Kind).HasMaxLength(20);
            e.Property(x=>x.LocationCode).HasMaxLength(40);
            e.Property(x=>x.StorageClass).HasMaxLength(20);
            e.Property(x=>x.Status).HasMaxLength(20);
            e.Property(x=>x.Error).HasMaxLength(100);
            e.Property(x=>x.RowVersion).IsRowVersion();
            e.HasIndex(x=>new { x.TenantId,x.Kind,x.ReplicaId }).IsUnique();
            e.HasIndex(x=>new { x.Status,x.LeaseUntilUtc });
        });
        modelBuilder.Entity<HlsColdRestore>(e =>
        {
            e.ToTable("HlsColdRestore"); e.HasKey(x=>x.Id);
            e.Property(x=>x.LocationCode).HasMaxLength(40);
            e.Property(x=>x.ObjectPrefix).HasMaxLength(500);
            e.Property(x=>x.Status).HasMaxLength(20);
            e.Property(x=>x.Tier).HasMaxLength(20);
            e.Property(x=>x.Error).HasMaxLength(100);
            e.Property(x=>x.RowVersion).IsRowVersion();
            e.HasIndex(x=>new { x.TenantId,x.ReplicaId }).IsUnique().HasFilter("[Status] IN ('Queued','Restoring','Available')");
            e.HasIndex(x=>new { x.Status,x.NextCheckUtc,x.LeaseUntilUtc });
        });
        modelBuilder.Entity<MediaColdRestore>(e =>
        {
            e.ToTable("MediaColdRestore"); e.HasKey(x=>x.Id);
            e.Property(x=>x.LocationCode).HasMaxLength(40);
            e.Property(x=>x.ObjectKey).HasMaxLength(500);
            e.Property(x=>x.Sha256).HasMaxLength(64);
            e.Property(x=>x.Status).HasMaxLength(20);
            e.Property(x=>x.Tier).HasMaxLength(20);
            e.Property(x=>x.Error).HasMaxLength(100);
            e.Property(x=>x.RowVersion).IsRowVersion();
            e.HasIndex(x=>new { x.TenantId,x.ReplicaId }).IsUnique().HasFilter("[Status] IN ('Queued','Restoring','Available')");
            e.HasIndex(x=>new { x.Status,x.NextCheckUtc,x.LeaseUntilUtc });
        });
        modelBuilder.Entity<MediaVariantRelocation>(e =>
        {
            e.ToTable("MediaVariantRelocation"); e.HasKey(x=>x.Id);
            e.Property(x=>x.CopyError).HasMaxLength(100);
            e.HasIndex(x=>new { x.AutoCopy,x.Status,x.CopyLeaseUntilUtc });
            e.Property(x=>x.SourceCode).HasMaxLength(40);
            e.Property(x=>x.DestinationCode).HasMaxLength(40);
            e.Property(x=>x.ObjectPrefix).HasMaxLength(500);
            e.Property(x=>x.Status).HasMaxLength(20);
            e.Property(x=>x.RowVersion).IsRowVersion();
            e.HasIndex(x=>new { x.TenantId,x.VariantId }).IsUnique().HasFilter("[Status]<>'Released'");
            e.HasIndex(x=>new { x.Status,x.DestinationCode });
        });
        modelBuilder.Entity<MediaReplicaDisposal>(e =>
        {
            e.ToTable("MediaReplicaDisposal"); e.HasKey(x=>x.Id);
            e.Property(x=>x.Kind).HasMaxLength(20);
            e.Property(x=>x.LocationCode).HasMaxLength(40);
            e.Property(x=>x.ObjectPrefix).HasMaxLength(500);
            e.Property(x=>x.Status).HasMaxLength(20);
            e.Property(x=>x.RowVersion).IsRowVersion();
            e.HasIndex(x=>new { x.TenantId,x.Kind,x.ReplicaId }).IsUnique().HasFilter("[Status]='Held'");
            e.HasIndex(x=>new { x.TenantId,x.Status,x.EligibleUtc });
        });
        modelBuilder.Entity<MediaRelocation>(e =>
        {
            e.ToTable("MediaRelocation"); e.HasKey(x=>x.Id);
            e.HasIndex(x=>new { x.TenantId,x.RecoveryReplicaId });
            e.Property(x=>x.SourceCode).HasMaxLength(40);
            e.Property(x=>x.DestinationCode).HasMaxLength(40);
            e.Property(x=>x.Sha256).HasMaxLength(64);
            e.Property(x=>x.Status).HasMaxLength(30);
            e.Property(x=>x.Purpose).HasMaxLength(20);
            e.Property(x=>x.CopyError).HasMaxLength(100);
            e.HasIndex(x=>new { x.AutoCopy,x.Status,x.CopyLeaseUntilUtc });
            e.Property(x=>x.RowVersion).IsRowVersion();
            e.HasIndex(x=>new { x.TenantId,x.AssetId }).IsUnique().HasFilter("[Status]<>'Released'");
            e.HasIndex(x=>new { x.Status,x.DestinationCode });
            e.HasOne<MediaAsset>().WithMany().HasForeignKey(x=>new { x.TenantId,x.AssetId })
                .HasPrincipalKey(x=>new { x.TenantId,x.Id }).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<MediaStorageLocation>().WithMany().HasForeignKey(x=>x.SourceCode).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<MediaStorageLocation>().WithMany().HasForeignKey(x=>x.DestinationCode).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<MediaVariantDisposal>(e =>
        {
            e.ToTable("MediaVariantDisposal"); e.HasKey(x=>x.Id);
            e.Property(x=>x.LocationCode).HasMaxLength(40);
            e.Property(x=>x.ObjectPrefix).HasMaxLength(500);
            e.Property(x=>x.Status).HasMaxLength(20);
            e.Property(x=>x.RowVersion).IsRowVersion();
            e.HasIndex(x=>new { x.TenantId,x.VariantId }).IsUnique().HasFilter("[Status]='Held'");
            e.HasIndex(x=>new { x.TenantId,x.Status,x.EligibleUtc });
        });
        modelBuilder.Entity<MediaVariantReplica>(e =>
        {
            e.ToTable("MediaVariantReplica"); e.HasKey(x=>x.Id);
            e.Property(x=>x.Purpose).HasMaxLength(20);
            e.HasIndex(x=>new { x.TenantId,x.ArchiveSourceReplicaId });
            e.Property(x=>x.SourceCode).HasMaxLength(40);
            e.Property(x=>x.DestinationCode).HasMaxLength(40);
            e.Property(x=>x.Status).HasMaxLength(20);
            e.Property(x=>x.Error).HasMaxLength(100);
            e.Property(x=>x.RowVersion).IsRowVersion();
            e.HasIndex(x=>new { x.TenantId,x.VariantId,x.DestinationCode }).IsUnique();
            e.HasIndex(x=>new { x.Status,x.LeaseUntilUtc });
            e.HasOne<MediaVariant>().WithMany().HasForeignKey(x=>new { x.TenantId,x.AssetId,x.VariantId })
                .HasPrincipalKey(x=>new { x.TenantId,x.AssetId,x.Id }).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<MediaStorageLocation>().WithMany().HasForeignKey(x=>x.SourceCode).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<MediaStorageLocation>().WithMany().HasForeignKey(x=>x.DestinationCode).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<MediaReplica>(e =>
        {
            e.ToTable("MediaReplica"); e.HasKey(x=>x.Id);
            e.HasIndex(x=>new { x.TenantId,x.ColdRestoreId });
            e.Property(x=>x.MultipartUploadId).HasMaxLength(1024);
            e.Property(x=>x.SourceCode).HasMaxLength(40);
            e.Property(x=>x.DestinationCode).HasMaxLength(40);
            e.Property(x=>x.Sha256).HasMaxLength(64);
            e.Property(x=>x.Status).HasMaxLength(20);
            e.Property(x=>x.Error).HasMaxLength(100);
            e.Property(x=>x.RowVersion).IsRowVersion();
            e.HasIndex(x=>new { x.TenantId,x.AssetId,x.DestinationCode }).IsUnique();
            e.HasIndex(x=>new { x.Status,x.LeaseUntilUtc });
            e.HasOne<MediaAsset>().WithMany().HasForeignKey(x=>new { x.TenantId,x.AssetId })
                .HasPrincipalKey(x=>new { x.TenantId,x.Id }).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<MediaStorageLocation>().WithMany().HasForeignKey(x=>x.SourceCode).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<MediaStorageLocation>().WithMany().HasForeignKey(x=>x.DestinationCode).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<MediaRetentionPolicy>(e =>
        {
            e.ToTable("MediaRetentionPolicy"); e.HasKey(x=>x.TenantId);
            e.Property(x=>x.RowVersion).IsRowVersion();
        });
        modelBuilder.Entity<TenantStoragePlacement>(e =>
        {
            e.ToTable("TenantStoragePlacement"); e.HasKey(x=>x.TenantId);
            e.Property(x=>x.LocationCode).HasMaxLength(40);
            e.Property(x=>x.RowVersion).IsRowVersion();
            e.HasOne<MediaStorageLocation>().WithMany().HasForeignKey(x=>x.LocationCode).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<TenantCdnRoute>(e=>
        {
            e.ToTable("TenantCdnRoute"); e.HasKey(x=>new {x.TenantId,x.Country,x.EdgeCode});
            e.Property(x=>x.Country).HasMaxLength(2).IsUnicode(false);
            e.Property(x=>x.EdgeCode).HasMaxLength(40).IsUnicode(false);
            e.Property(x=>x.RowVersion).IsRowVersion();
        });
        modelBuilder.Entity<TenantStorageRegion>(e=>
        {
            e.ToTable("TenantStorageRegion"); e.HasKey(x=>x.TenantId);
            e.Property(x=>x.Country).HasMaxLength(2).IsUnicode(false);
            e.Property(x=>x.RowVersion).IsRowVersion();
        });
        modelBuilder.Entity<MediaStorageLocation>(e =>
        {
            e.ToTable("MediaStorageLocation"); e.HasKey(x=>x.Code);
            e.Property(x=>x.Country).HasMaxLength(2).IsUnicode(false);
            e.Property(x=>x.Code).HasMaxLength(40);
            e.Property(x=>x.Name).HasMaxLength(100);
            e.Property(x=>x.RowVersion).IsRowVersion();
        });
        modelBuilder.Entity<MediaWatermarkPolicy>(e =>
        {
            e.ToTable("MediaWatermarkPolicy"); e.HasKey(x=>x.TenantId);
            e.Property(x=>x.Text).HasMaxLength(100);
            e.HasOne<MediaAsset>().WithMany().HasForeignKey(x=>new { x.TenantId,x.LogoAssetId }).HasPrincipalKey(x=>new { x.TenantId,x.Id }).OnDelete(DeleteBehavior.Restrict);
            e.Property(x=>x.Position).HasMaxLength(20);
            e.Property(x=>x.RowVersion).IsRowVersion();
        });
        modelBuilder.Entity<MediaCaption>(e =>
        {
            e.ToTable("MediaCaption"); e.HasKey(x=>x.Id);
            e.HasIndex(x=>new { x.TenantId,x.AssetId,x.Language,x.Kind }).IsUnique();
            e.Property(x=>x.Kind).HasMaxLength(20).IsUnicode(false);
            e.Property(x=>x.Language).HasMaxLength(20);
            e.Property(x=>x.Label).HasMaxLength(80);
            e.Property(x=>x.RowVersion).IsRowVersion();
            e.HasOne<MediaAsset>().WithMany().HasForeignKey(x=>new { x.TenantId,x.AssetId })
                .HasPrincipalKey(x=>new { x.TenantId,x.Id }).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<MediaQuarantine>(e =>
        {
            e.ToTable("MediaQuarantine");
            e.HasKey(x => x.Id);
            e.Property(x => x.ObjectKey).HasMaxLength(500);
            e.Property(x => x.ETag).HasMaxLength(200);
            e.Property(x => x.Status).HasMaxLength(20);
            e.Property(x => x.RowVersion).IsRowVersion();
            e.HasIndex(x => new { x.TenantId, x.Status, x.EligibleUtc });
            e.Property(x=>x.StorageLocationCode).HasMaxLength(40);
            e.HasOne<MediaStorageLocation>().WithMany().HasForeignKey(x=>x.StorageLocationCode).OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(x => new { x.TenantId, x.StorageLocationCode, x.ObjectKey }).IsUnique().HasFilter("[Status]='Held'");
        });
        modelBuilder.Entity<MediaCover>(e =>
        {
            e.ToTable("MediaCover");
            e.HasKey(x => new { x.TenantId, x.ContentId });
            e.Property(x => x.RowVersion).IsRowVersion();
            e.HasOne<MediaAsset>().WithMany().HasForeignKey(x => new { x.TenantId, x.AssetId })
                .HasPrincipalKey(x => new { x.TenantId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<MediaMultipartUpload>(e =>
        {
            e.ToTable("MediaMultipartUpload");
            e.HasKey(x => new { x.TenantId, x.AssetId });
            e.Property(x => x.UploadId).HasMaxLength(1024);
            e.Property(x => x.ServerSourceSha256).HasMaxLength(64).IsUnicode(false);
            e.HasIndex(x => x.NextRecoveryUtc);
            e.Property(x => x.RowVersion).IsRowVersion();
            e.HasIndex(x => x.ExpiresUtc);
            e.HasOne<MediaAsset>().WithMany().HasForeignKey(x => new { x.TenantId, x.AssetId })
                .HasPrincipalKey(x => new { x.TenantId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<MediaAsset>(e =>
        {
            e.ToTable("MediaAsset"); e.HasKey(x => x.Id);
            e.HasAlternateKey(x => new { x.TenantId, x.Id });
            e.HasIndex(x => new { x.TenantId, x.ContentId });
            e.Property(x => x.Name).HasMaxLength(255);
            e.Property(x => x.ContentType).HasMaxLength(100);
            e.Property(x => x.Status).HasMaxLength(20);
            e.Property(x => x.StorageKey).HasMaxLength(500);
            e.Property(x=>x.StorageLocationCode).HasMaxLength(40);
            e.HasOne<MediaStorageLocation>().WithMany().HasForeignKey(x=>x.StorageLocationCode).OnDelete(DeleteBehavior.Restrict);
            e.Property(x => x.Sha256).HasMaxLength(64);
            e.Property(x => x.ProcessingError).HasMaxLength(100);
            e.HasIndex(x => new { x.Status, x.ProcessingLeaseUntilUtc });
            e.HasIndex(x => new { x.TenantId, x.Sha256 });
            e.Property(x => x.RowVersion).IsRowVersion();
        });
        modelBuilder.Entity<MediaVariantTrack>(e=>
        {
            e.ToTable("MediaVariantTrack");
            e.HasKey(x=>new {x.TenantId,x.AssetId,x.VariantId,x.Rendition});
            e.Property(x=>x.Rendition).HasMaxLength(8).IsUnicode(false);
            e.Property(x=>x.Kind).HasMaxLength(10).IsUnicode(false);
            e.Property(x=>x.Language).HasMaxLength(64).IsUnicode(false);
            e.HasOne<MediaVariant>().WithMany(x=>x.Tracks).HasForeignKey(x=>new {x.TenantId,x.AssetId,x.VariantId})
                .HasPrincipalKey(x=>new {x.TenantId,x.AssetId,x.Id}).OnDelete(DeleteBehavior.Cascade);
        });
        modelBuilder.Entity<MediaVariant>(e =>
        {
            e.ToTable("MediaVariant"); e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.TenantId, x.AssetId, x.Format }).IsUnique().HasFilter("[IsActive]=1");
            e.HasOne<MediaAsset>().WithMany().HasForeignKey(x => new { x.TenantId, x.AssetId })
                .HasPrincipalKey(x => new { x.TenantId, x.Id }).OnDelete(DeleteBehavior.Restrict);
            e.Property(x => x.Format).HasMaxLength(20);
            e.Property(x => x.ObjectPrefix).HasMaxLength(500);
            e.Property(x=>x.StorageLocationCode).HasMaxLength(40);
            e.HasOne<MediaStorageLocation>().WithMany().HasForeignKey(x=>x.StorageLocationCode).OnDelete(DeleteBehavior.Restrict);
            e.Property(x => x.ManifestName).HasMaxLength(100);
        });
        modelBuilder.Entity<MediaOutbox>(e =>
        {
            e.ToTable("MediaOutbox"); e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.PublishedUtc, x.NextAttemptUtc });
            e.Property(x => x.Type).HasMaxLength(100);
        });
    }
}
