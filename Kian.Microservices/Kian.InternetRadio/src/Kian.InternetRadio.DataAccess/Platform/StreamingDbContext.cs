using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.DataAccess.Platform;

public sealed class StreamingDbContext(DbContextOptions<StreamingDbContext> options) : DbContext(options)
{
    public DbSet<LiveFailoverEvent> LiveFailoverEvents => Set<LiveFailoverEvent>();
    public DbSet<LiveTranscodingLease> LiveTranscodingLeases => Set<LiveTranscodingLease>();
    public DbSet<BroadcastPlan> BroadcastPlans => Set<BroadcastPlan>();
    public DbSet<BroadcastSlot> BroadcastSlots => Set<BroadcastSlot>();
    public DbSet<BroadcastExecution> BroadcastExecutions => Set<BroadcastExecution>();
    public DbSet<LiveAudienceSession> LiveAudienceSessions => Set<LiveAudienceSession>();
    public DbSet<LivePublisherLease> LivePublisherLeases => Set<LivePublisherLease>();
    public DbSet<LiveIngestCredential> LiveIngestCredentials => Set<LiveIngestCredential>();
    public DbSet<LiveChannel> LiveChannelRows => Set<LiveChannel>();
    public DbSet<LiveSource> LiveSourceRows => Set<LiveSource>();
    public DbSet<LiveOutput> LiveOutputRows => Set<LiveOutput>();
    public DbSet<LiveSchedule> LiveScheduleRows => Set<LiveSchedule>();
    public DbSet<LiveHealth> LiveHealthRows => Set<LiveHealth>();
    public DbSet<LiveRecording> LiveRecordingRows => Set<LiveRecording>();
    public DbSet<LiveAdBreak> LiveAdBreakRows => Set<LiveAdBreak>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<LiveFailoverEvent>(e=>
        {
            e.ToTable("LiveFailoverEvent");e.HasKey(x=>x.Id);
            e.Property(x=>x.Kind).HasMaxLength(20).IsRequired();
            e.HasIndex(x=>x.PublisherLeaseId).IsUnique();
            e.HasIndex(x=>new{x.TenantId,x.ChannelId,x.OccurredUtc});
            e.HasOne<LivePublisherLease>().WithMany().HasForeignKey(x=>new{x.TenantId,x.ChannelId,x.PublisherLeaseId})
                .HasPrincipalKey(x=>new{x.TenantId,x.ChannelId,x.Id}).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<LivePublisherLease>().WithMany().HasForeignKey(x=>new{x.TenantId,x.ChannelId,x.PreviousPublisherLeaseId})
                .HasPrincipalKey(x=>new{x.TenantId,x.ChannelId,x.Id}).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<LiveTranscodingLease>(e=>
        {
            e.ToTable("LiveTranscodingLease");e.HasKey(x=>x.Id);
            e.Property(x=>x.EndReason).HasMaxLength(20);
            e.HasIndex(x=>new{x.SnapshotCleanupRetryUtc,x.EndedUtc}).HasFilter("[SnapshotCleanedUtc] IS NULL AND [EndedUtc] IS NOT NULL");
            e.Property(x=>x.RowVersion).IsRowVersion();
            e.HasOne<LivePublisherLease>().WithMany().HasForeignKey(x=>new{x.TenantId,x.ChannelId,x.PublisherLeaseId})
                .HasPrincipalKey(x=>new{x.TenantId,x.ChannelId,x.Id}).OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(x=>x.PublisherLeaseId).IsUnique().HasFilter("[EndedUtc] IS NULL");
            e.HasIndex(x=>new{x.TenantId,x.ExpiresUtc}).HasFilter("[EndedUtc] IS NULL");
        });
        modelBuilder.Entity<BroadcastPlan>(e =>
        {
            e.ToTable("BroadcastPlan"); e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.TenantId, x.ChannelId, x.BroadcastDate, x.Revision }).IsUnique();
            e.HasIndex(x => new { x.TenantId, x.ChannelId, x.BroadcastDate }).IsUnique().HasFilter("[Status] = 'Published'");
            e.Property(x => x.Status).HasMaxLength(20); e.Property(x => x.TimeZoneId).HasMaxLength(100);
            e.Property(x => x.RowVersion).IsRowVersion();
            e.HasOne<LiveChannel>().WithMany().HasForeignKey(x => x.ChannelId).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<BroadcastSlot>(e =>
        {
            e.ToTable("BroadcastSlot"); e.HasKey(x => x.Id);
            e.HasAlternateKey(x => new { x.PlanId, x.Id });
            e.HasIndex(x => new { x.PlanId, x.StartUtc }).IsUnique();
            e.Property(x => x.Title).HasMaxLength(300); e.Property(x => x.Kind).HasMaxLength(20);
            e.Property(x => x.TimingMode).HasMaxLength(20);
            e.HasOne<BroadcastPlan>().WithMany().HasForeignKey(x => x.PlanId).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<BroadcastExecution>(e =>
        {
            e.ToTable("BroadcastExecution"); e.HasKey(x => x.Id); e.HasIndex(x => x.EventId).IsUnique();
            e.HasIndex(x => new { x.PlanId, x.RecordedUtc });
            e.Property(x => x.EventType).HasMaxLength(20); e.Property(x => x.Detail).HasMaxLength(1000);
            e.HasOne<BroadcastSlot>().WithMany().HasForeignKey(x => new { x.PlanId, x.SlotId })
                .HasPrincipalKey(x => new { x.PlanId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<LiveAudienceSession>(e=>
        {
            e.ToTable("LiveAudienceSession");e.HasKey(x=>x.Id);
            e.HasOne<LivePublisherLease>().WithMany().HasForeignKey(x=>new {x.TenantId,x.ChannelId,x.PublisherLeaseId}).HasPrincipalKey(x=>new {x.TenantId,x.ChannelId,x.Id}).OnDelete(DeleteBehavior.Restrict);
            e.Property(x=>x.RowVersion).IsRowVersion();
            e.HasOne<LiveChannel>().WithMany().HasForeignKey(x=>new {x.TenantId,x.ChannelId}).HasPrincipalKey(x=>new {x.TenantId,x.Id}).OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(x=>new {x.TenantId,x.ChannelId,x.ExpiresUtc}).HasFilter("[EndedUtc] IS NULL");
            e.HasIndex(x=>new {x.TenantId,x.UserId,x.ExpiresUtc}).HasFilter("[EndedUtc] IS NULL");
        });
        modelBuilder.Entity<LivePublisherLease>(e=>
        {
            e.ToTable("LivePublisherLease");e.HasKey(x=>x.Id);
            e.Property(x=>x.EndReason).HasMaxLength(20);
            e.HasAlternateKey(x=>new {x.TenantId,x.ChannelId,x.Id});
            e.Property(x=>x.RowVersion).IsRowVersion();
            e.HasOne<LiveChannel>().WithMany().HasForeignKey(x=>new {x.TenantId,x.ChannelId}).HasPrincipalKey(x=>new {x.TenantId,x.Id}).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<LiveSource>().WithMany().HasForeignKey(x=>new {x.ChannelId,x.SourceId}).HasPrincipalKey(x=>new {x.ChannelId,x.Id}).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<LiveIngestCredential>().WithMany().HasForeignKey(x=>new {x.TenantId,x.ChannelId,x.SourceId,x.CredentialId}).HasPrincipalKey(x=>new {x.TenantId,x.ChannelId,x.SourceId,x.Id}).OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(x=>new {x.TenantId,x.ChannelId}).IsUnique().HasFilter("[EndedUtc] IS NULL");
        });
        modelBuilder.Entity<LiveIngestCredential>(e=>
        {
            e.ToTable("LiveIngestCredential");e.HasKey(x=>x.Id);
            e.HasAlternateKey(x=>new {x.TenantId,x.ChannelId,x.SourceId,x.Id});
            e.Property(x=>x.Digest).HasColumnType("binary(32)");
            e.Property(x=>x.RowVersion).IsRowVersion();
            e.HasOne<LiveChannel>().WithMany().HasForeignKey(x=>new {x.TenantId,x.ChannelId})
                .HasPrincipalKey(x=>new {x.TenantId,x.Id}).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<LiveSource>().WithMany().HasForeignKey(x=>new {x.ChannelId,x.SourceId})
                .HasPrincipalKey(x=>new {x.ChannelId,x.Id}).OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(x=>new {x.TenantId,x.ChannelId,x.SourceId}).IsUnique().HasFilter("[RevokedUtc] IS NULL");
        });
        modelBuilder.Entity<LiveChannel>(entity =>
        {
            entity.ToTable("LiveChannel");
            entity.HasAlternateKey(x=>new {x.TenantId,x.Id});
            entity.Property(x=>x.RowVersion).IsRowVersion();
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Title).HasMaxLength(200).IsRequired();
            entity.Property(x => x.Description).HasMaxLength(2000).IsRequired();
            entity.Property(x => x.MediaKind).HasMaxLength(20).IsRequired();
            entity.Property(x => x.TimeZoneId).HasMaxLength(100).IsRequired();
            entity.Property(x => x.PosterKey).HasMaxLength(500).IsRequired();
            entity.Property(x => x.Status).HasMaxLength(20).IsRequired();
        });
        modelBuilder.Entity<LiveSource>(entity =>
        {
            entity.ToTable("LiveSource");
            entity.Property(x=>x.RowVersion).IsRowVersion();
            entity.HasAlternateKey(x=>new {x.ChannelId,x.Id});
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Protocol).HasMaxLength(20).IsRequired();
            entity.Property(x => x.EndpointRef).HasMaxLength(500).IsRequired();
            entity.Property(x => x.SecretRef).HasMaxLength(200).IsRequired();
        });
        modelBuilder.Entity<LiveOutput>(entity =>
        {
            entity.ToTable("LiveOutput");
            entity.Property(x=>x.RowVersion).IsRowVersion();
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Protocol).HasMaxLength(20).IsRequired();
            entity.Property(x => x.PlaybackKey).HasMaxLength(500).IsRequired();
        });
        modelBuilder.Entity<LiveSchedule>(entity =>
        {
            entity.ToTable("LiveSchedule");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Title).HasMaxLength(200).IsRequired();
        });
        modelBuilder.Entity<LiveHealth>(entity =>
        {
            entity.ToTable("LiveHealth");
            entity.HasKey(x => x.Id);

        });
        modelBuilder.Entity<LiveRecording>(entity =>
        {
            entity.ToTable("LiveRecording");
            entity.Property(x=>x.ReplayNote).HasMaxLength(500);
            entity.HasIndex(x=>new{x.TenantId,x.ChannelId,x.ReplayUntilUtc}).HasFilter("[ReplayApproved]=1");
            entity.HasIndex(x=>x.GenerationId).IsUnique().HasFilter("[GenerationId] IS NOT NULL");
            entity.HasIndex(x=>new{x.TenantId,x.ChannelId,x.StartedUtc});
            entity.HasIndex(x=>new{x.Status,x.RetainUntilUtc});
            entity.HasOne<LivePublisherLease>().WithMany().HasForeignKey(x=>new{x.TenantId,x.ChannelId,x.PublisherLeaseId}).HasPrincipalKey(x=>new{x.TenantId,x.ChannelId,x.Id}).OnDelete(DeleteBehavior.Restrict);
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Status).HasMaxLength(20).IsRequired();
            entity.Property(x => x.StorageKey).HasMaxLength(500).IsRequired();
        });
        modelBuilder.Entity<LiveAdBreak>(entity =>
        {
            entity.ToTable("LiveAdBreak");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.CueId).HasMaxLength(100).IsRequired();
            entity.Property(x => x.Status).HasMaxLength(20).IsRequired();
        });
        modelBuilder.Entity<LiveChannel>().HasIndex(x => new { x.TenantId, x.CenterId });
        modelBuilder.Entity<LiveSchedule>().HasIndex(x => new { x.ChannelId, x.StartUtc });
        modelBuilder.Entity<LiveAdBreak>().HasIndex(x => new { x.ChannelId, x.CueId }).IsUnique().HasFilter(null);
        modelBuilder.Entity<LiveHealth>().HasIndex(x => new { x.ChannelId, x.CheckedUtc });
        modelBuilder.Entity<LiveSource>().HasOne<LiveChannel>().WithMany().HasForeignKey(x => x.ChannelId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<LiveOutput>().HasOne<LiveChannel>().WithMany().HasForeignKey(x => x.ChannelId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<LiveSchedule>().HasOne<LiveChannel>().WithMany().HasForeignKey(x => x.ChannelId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<LiveHealth>().HasOne<LiveChannel>().WithMany().HasForeignKey(x => x.ChannelId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<LiveHealth>().HasOne<LiveSource>().WithMany().HasForeignKey(x => new {x.ChannelId,x.SourceId}).HasPrincipalKey(x=>new {x.ChannelId,x.Id}).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<LiveRecording>().HasOne<LiveChannel>().WithMany().HasForeignKey(x => x.ChannelId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<LiveAdBreak>().HasOne<LiveChannel>().WithMany().HasForeignKey(x => x.ChannelId).OnDelete(DeleteBehavior.Restrict);
    }
}
