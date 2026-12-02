using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.DataAccess.Platform;

public sealed class StreamingDbContext(DbContextOptions<StreamingDbContext> options) : DbContext(options)
{
    public DbSet<LiveChannel> LiveChannelRows => Set<LiveChannel>();
    public DbSet<LiveSource> LiveSourceRows => Set<LiveSource>();
    public DbSet<LiveOutput> LiveOutputRows => Set<LiveOutput>();
    public DbSet<LiveSchedule> LiveScheduleRows => Set<LiveSchedule>();
    public DbSet<LiveHealth> LiveHealthRows => Set<LiveHealth>();
    public DbSet<LiveRecording> LiveRecordingRows => Set<LiveRecording>();
    public DbSet<LiveAdBreak> LiveAdBreakRows => Set<LiveAdBreak>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<LiveChannel>(entity =>
        {
            entity.ToTable("LiveChannel");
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
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Protocol).HasMaxLength(20).IsRequired();
            entity.Property(x => x.EndpointRef).HasMaxLength(500).IsRequired();
            entity.Property(x => x.SecretRef).HasMaxLength(200).IsRequired();
        });
        modelBuilder.Entity<LiveOutput>(entity =>
        {
            entity.ToTable("LiveOutput");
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
        modelBuilder.Entity<LiveHealth>().HasOne<LiveSource>().WithMany().HasForeignKey(x => x.SourceId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<LiveRecording>().HasOne<LiveChannel>().WithMany().HasForeignKey(x => x.ChannelId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<LiveAdBreak>().HasOne<LiveChannel>().WithMany().HasForeignKey(x => x.ChannelId).OnDelete(DeleteBehavior.Restrict);
    }
}
