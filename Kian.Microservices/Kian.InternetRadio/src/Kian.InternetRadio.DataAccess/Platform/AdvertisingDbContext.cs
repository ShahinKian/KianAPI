using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.DataAccess.Platform;

public sealed class AdvertisingDbContext(DbContextOptions<AdvertisingDbContext> options) : DbContext(options)
{
    public DbSet<AdvertisingPolicy> AdvertisingPolicyRows => Set<AdvertisingPolicy>();
    public DbSet<Advertiser> AdvertiserRows => Set<Advertiser>();
    public DbSet<AdCategory> AdCategoryRows => Set<AdCategory>();
    public DbSet<AdCampaign> AdCampaignRows => Set<AdCampaign>();
    public DbSet<AdCreative> AdCreativeRows => Set<AdCreative>();
    public DbSet<AdTarget> AdTargetRows => Set<AdTarget>();
    public DbSet<ContextCategory> ContextCategoryRows => Set<ContextCategory>();
    public DbSet<AdExclusivity> AdExclusivityRows => Set<AdExclusivity>();
    public DbSet<AdContract> AdContractRows => Set<AdContract>();
    public DbSet<AdDelivery> AdDeliveryRows => Set<AdDelivery>();
    public DbSet<AdPlaybackEvent> AdPlaybackEventRows => Set<AdPlaybackEvent>();
    public DbSet<AdProductionOrder> AdProductionOrderRows => Set<AdProductionOrder>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<AdvertisingPolicy>(entity =>
        {
            entity.ToTable("AdvertisingPolicy");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Mode).HasMaxLength(30).IsRequired();
        });
        modelBuilder.Entity<Advertiser>(entity =>
        {
            entity.ToTable("Advertiser");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Name).HasMaxLength(200).IsRequired();
            entity.Property(x => x.Industry).HasMaxLength(100).IsRequired();
        });
        modelBuilder.Entity<AdCategory>(entity =>
        {
            entity.ToTable("AdCategory");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Name).HasMaxLength(150).IsRequired();
        });
        modelBuilder.Entity<AdCampaign>(entity =>
        {
            entity.ToTable("AdCampaign");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Name).HasMaxLength(200).IsRequired();
            entity.Property(x => x.Budget).HasPrecision(19, 4);
            entity.Property(x => x.Currency).HasMaxLength(3).IsRequired();
            entity.Property(x => x.PricingModel).HasMaxLength(20).IsRequired();
            entity.Property(x => x.UnitPrice).HasPrecision(19, 4);
        });
        modelBuilder.Entity<AdCreative>(entity =>
        {
            entity.ToTable("AdCreative");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Name).HasMaxLength(200).IsRequired();
            entity.Property(x => x.MediaKey).HasMaxLength(500).IsRequired();
            entity.Property(x => x.MediaKind).HasMaxLength(20).IsRequired();
        });
        modelBuilder.Entity<AdTarget>(entity =>
        {
            entity.ToTable("AdTarget");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Placement).HasMaxLength(20).IsRequired();
        });
        modelBuilder.Entity<ContextCategory>(entity =>
        {
            entity.ToTable("ContextCategory");
            entity.HasKey(x => x.Id);

        });
        modelBuilder.Entity<AdExclusivity>(entity =>
        {
            entity.ToTable("AdExclusivity");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Placement).HasMaxLength(20).IsRequired();
        });
        modelBuilder.Entity<AdContract>(entity =>
        {
            entity.ToTable("AdContract");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.PlatformRevenuePercent).HasPrecision(19, 4);
            entity.Property(x => x.ContractValue).HasPrecision(19, 4);
            entity.Property(x => x.Currency).HasMaxLength(3).IsRequired();
            entity.Property(x => x.Status).HasMaxLength(20).IsRequired();
        });
        modelBuilder.Entity<AdDelivery>(entity =>
        {
            entity.ToTable("AdDelivery");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.BreakKey).HasMaxLength(100).IsRequired();
            entity.Property(x => x.Placement).HasMaxLength(20).IsRequired();
        });
        modelBuilder.Entity<AdPlaybackEvent>(entity =>
        {
            entity.ToTable("AdPlaybackEvent");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.EventType).HasMaxLength(20).IsRequired();
        });
        modelBuilder.Entity<AdProductionOrder>(entity =>
        {
            entity.ToTable("AdProductionOrder");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Brief).HasMaxLength(4000).IsRequired();
            entity.Property(x => x.Status).HasMaxLength(20).IsRequired();
        });
        modelBuilder.Entity<AdvertisingPolicy>().HasIndex(x => new { x.TenantId, x.CenterId }).IsUnique().HasFilter(null);
        modelBuilder.Entity<ContextCategory>().HasIndex(x => new { x.TenantId, x.CenterId, x.ContentId, x.CategoryId }).IsUnique().HasFilter(null);
        modelBuilder.Entity<AdDelivery>().HasIndex(x => new { x.TenantId, x.UserId, x.SessionId, x.BreakKey }).IsUnique().HasFilter(null);
        modelBuilder.Entity<AdDelivery>().HasIndex(x => new { x.CampaignId, x.CreatedUtc });
        modelBuilder.Entity<AdPlaybackEvent>().HasIndex(x => new { x.DeliveryId, x.EventType }).IsUnique().HasFilter(null);
        modelBuilder.Entity<AdTarget>().HasIndex(x => new { x.TenantId, x.CenterId, x.CategoryId });
        modelBuilder.Entity<AdExclusivity>().HasIndex(x => new { x.TenantId, x.StartUtc, x.EndUtc });
        modelBuilder.Entity<AdCategory>().HasOne<AdCategory>().WithMany().HasForeignKey(x => x.ParentId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<AdCampaign>().HasOne<Advertiser>().WithMany().HasForeignKey(x => x.AdvertiserId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<AdCreative>().HasOne<AdCampaign>().WithMany().HasForeignKey(x => x.CampaignId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<AdTarget>().HasOne<AdCampaign>().WithMany().HasForeignKey(x => x.CampaignId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<AdTarget>().HasOne<AdCategory>().WithMany().HasForeignKey(x => x.CategoryId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<ContextCategory>().HasOne<AdCategory>().WithMany().HasForeignKey(x => x.CategoryId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<AdExclusivity>().HasOne<Advertiser>().WithMany().HasForeignKey(x => x.AdvertiserId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<AdExclusivity>().HasOne<AdCategory>().WithMany().HasForeignKey(x => x.CategoryId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<AdContract>().HasOne<Advertiser>().WithMany().HasForeignKey(x => x.AdvertiserId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<AdContract>().HasOne<AdCampaign>().WithMany().HasForeignKey(x => x.CampaignId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<AdDelivery>().HasOne<AdCampaign>().WithMany().HasForeignKey(x => x.CampaignId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<AdDelivery>().HasOne<AdCreative>().WithMany().HasForeignKey(x => x.CreativeId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<AdPlaybackEvent>().HasOne<AdDelivery>().WithMany().HasForeignKey(x => x.DeliveryId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<AdProductionOrder>().HasOne<Advertiser>().WithMany().HasForeignKey(x => x.AdvertiserId).OnDelete(DeleteBehavior.Restrict);
    }
}
