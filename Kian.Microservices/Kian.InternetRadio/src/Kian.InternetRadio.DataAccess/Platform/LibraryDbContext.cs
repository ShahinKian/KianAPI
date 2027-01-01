using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.DataAccess.Platform;

public sealed class LibraryDbContext(DbContextOptions<LibraryDbContext> options) : DbContext(options)
{
    public DbSet<LibraryContentTranslation> ContentTranslations => Set<LibraryContentTranslation>();
    public DbSet<ContentCategoryTranslation> CategoryTranslations => Set<ContentCategoryTranslation>();
    public DbSet<ContentPersonTranslation> PersonTranslations => Set<ContentPersonTranslation>();
    public DbSet<DrmProtectionPolicy> DrmProtectionPolicies => Set<DrmProtectionPolicy>();
    public DbSet<DrmPackagingAudit> DrmPackagingAudits => Set<DrmPackagingAudit>();
    public DbSet<DrmPackagingJob> DrmPackagingJobs => Set<DrmPackagingJob>();
    public DbSet<DrmVerificationAudit> DrmVerificationAudits => Set<DrmVerificationAudit>();
    public DbSet<DrmVerificationJob> DrmVerificationJobs => Set<DrmVerificationJob>();
    public DbSet<DrmPackage> DrmPackages => Set<DrmPackage>();
    public DbSet<DrmPolicyAudit> DrmPolicyAudits => Set<DrmPolicyAudit>();
    public DbSet<HlsKeyVersion> HlsKeyVersions => Set<HlsKeyVersion>();
    public DbSet<HlsKeyLifecycleAudit> HlsKeyLifecycleAudits => Set<HlsKeyLifecycleAudit>();
    public DbSet<AudiencePackageAudit> AudiencePackageAudits => Set<AudiencePackageAudit>();
    public DbSet<AudiencePackage> AudiencePackages => Set<AudiencePackage>();
    public DbSet<AudiencePackageContent> AudiencePackageContents => Set<AudiencePackageContent>();
    public DbSet<AudiencePackageMembership> AudiencePackageMemberships => Set<AudiencePackageMembership>();
    public DbSet<ContentAccessAudit> ContentAccessAudits => Set<ContentAccessAudit>();
    public DbSet<ContentAccessPolicy> ContentAccessPolicies => Set<ContentAccessPolicy>();
    public DbSet<ContentAccessGrant> ContentAccessGrants => Set<ContentAccessGrant>();
    public DbSet<ContentRegionalRight> RegionalRights => Set<ContentRegionalRight>();
    public DbSet<ContentRights> Rights => Set<ContentRights>();
    public DbSet<ContentRevision> Revisions => Set<ContentRevision>();
    public DbSet<ContentCategory> Categories => Set<ContentCategory>();
    public DbSet<ContentCategoryLink> CategoryLinks => Set<ContentCategoryLink>();
    public DbSet<ContentPerson> People => Set<ContentPerson>();
    public DbSet<ContentCredit> Credits => Set<ContentCredit>();
    public DbSet<ContentKeyword> Keywords => Set<ContentKeyword>();
    public DbSet<PlaybackWatermarkPolicy> PlaybackWatermarkPolicies => Set<PlaybackWatermarkPolicy>();
    public DbSet<PlaybackWatermarkAudit> PlaybackWatermarkAudits => Set<PlaybackWatermarkAudit>();
    public DbSet<PlaybackQualityEvent> PlaybackQualityEvents => Set<PlaybackQualityEvent>();
    public DbSet<PlaybackSession> PlaybackSessions => Set<PlaybackSession>();
    public DbSet<Brand> Brands => Set<Brand>();
    public DbSet<BrandCenter> BrandCenters => Set<BrandCenter>();
    public DbSet<DiscoverySelection> DiscoverySelections => Set<DiscoverySelection>();
    public DbSet<PersonalPlaylist> PersonalPlaylists => Set<PersonalPlaylist>();
    public DbSet<PersonalPlaylistItem> PersonalPlaylistItems => Set<PersonalPlaylistItem>();
    public DbSet<PersonalLibraryItem> PersonalLibraryItems => Set<PersonalLibraryItem>();
    public DbSet<LibraryContent> Contents => Set<LibraryContent>();
    public DbSet<LibraryPublication> Publications => Set<LibraryPublication>();
    public DbSet<LibraryRelation> Relations => Set<LibraryRelation>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        ContentMetadataConfiguration.Configure(modelBuilder);
        modelBuilder.Entity<LibraryContentTranslation>(e=>
        {
            e.ToTable("LibraryContentTranslation"); e.HasKey(x=>new {x.TenantId,x.ContentId,x.Culture});
            e.Property(x=>x.Culture).HasMaxLength(64).IsUnicode(false);
            e.Property(x=>x.Title).HasMaxLength(300);
            e.Property(x=>x.Description).HasMaxLength(4000);
            e.Property(x=>x.SeoTitle).HasMaxLength(300);
            e.Property(x=>x.SeoDescription).HasMaxLength(500);
            e.Property(x=>x.RowVersion).IsRowVersion();
            e.HasOne<LibraryContent>().WithMany().HasForeignKey(x=>new {x.TenantId,x.ContentId})
                .HasPrincipalKey(x=>new {x.TenantId,x.Id}).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<ContentCategoryTranslation>(e=>
        {
            e.ToTable("ContentCategoryTranslation"); e.HasKey(x=>new {x.TenantId,x.CategoryId,x.Culture});
            e.Property(x=>x.Culture).HasMaxLength(64).IsUnicode(false);
            e.Property(x=>x.Name).HasMaxLength(200);
            e.Property(x=>x.RowVersion).IsRowVersion();
            e.HasOne<ContentCategory>().WithMany().HasForeignKey(x=>new {x.TenantId,x.CategoryId})
                .HasPrincipalKey(x=>new {x.TenantId,x.Id}).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<ContentPersonTranslation>(e=>
        {
            e.ToTable("ContentPersonTranslation"); e.HasKey(x=>new {x.TenantId,x.PersonId,x.Culture});
            e.Property(x=>x.Culture).HasMaxLength(64).IsUnicode(false);
            e.Property(x=>x.Name).HasMaxLength(200);
            e.Property(x=>x.Biography).HasMaxLength(2000);
            e.Property(x=>x.RowVersion).IsRowVersion();
            e.HasOne<ContentPerson>().WithMany().HasForeignKey(x=>new {x.TenantId,x.PersonId})
                .HasPrincipalKey(x=>new {x.TenantId,x.Id}).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<DiscoverySelection>(e=>
        {
            e.ToTable("DiscoverySelection");
            e.HasKey(x=>new {x.TenantId,x.CenterId,x.ContentId});
            e.HasIndex(x=>new {x.TenantId,x.CenterId,x.Position}).IsUnique();
            e.HasOne<LibraryContent>().WithMany().HasForeignKey(x=>new {x.TenantId,x.ContentId})
                .HasPrincipalKey(x=>new {x.TenantId,x.Id}).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<PersonalPlaylist>(e=>
        {
            e.ToTable("PersonalPlaylist");
            e.HasKey(x=>new {x.TenantId,x.CenterId,x.UserId,x.Id});
            e.Property(x=>x.Title).HasMaxLength(200);
            e.Property(x=>x.RowVersion).IsRowVersion();
            e.HasIndex(x=>new {x.TenantId,x.CenterId,x.UserId,x.UpdatedUtc,x.Id});
        });
        modelBuilder.Entity<PersonalPlaylistItem>(e=>
        {
            e.ToTable("PersonalPlaylistItem");
            e.HasKey(x=>new {x.TenantId,x.CenterId,x.UserId,x.PlaylistId,x.Position});
            e.HasIndex(x=>new {x.TenantId,x.CenterId,x.UserId,x.PlaylistId,x.ContentId}).IsUnique();
            e.HasOne<PersonalPlaylist>().WithMany().HasForeignKey(x=>new {x.TenantId,x.CenterId,x.UserId,Id=x.PlaylistId})
                .OnDelete(DeleteBehavior.Cascade);
            e.HasOne<LibraryContent>().WithMany().HasForeignKey(x=>new {x.TenantId,x.ContentId})
                .HasPrincipalKey(x=>new {x.TenantId,x.Id}).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<PersonalLibraryItem>(e=>
        {
            e.ToTable("PersonalLibraryItem");
            e.HasKey(x=>new {x.TenantId,x.CenterId,x.UserId,x.Kind,x.ContentId});
            e.Property(x=>x.Kind).HasMaxLength(16).IsUnicode(false);
            e.HasIndex(x=>new {x.TenantId,x.CenterId,x.UserId,x.Kind,x.CreatedUtc,x.ContentId});
            e.HasOne<LibraryContent>().WithMany().HasForeignKey(x=>new {x.TenantId,x.ContentId})
                .HasPrincipalKey(x=>new {x.TenantId,x.Id}).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<DrmProtectionPolicy>(e=>
        {
            e.ToTable("DrmProtectionPolicy"); e.HasKey(x=>x.TenantId);
            e.Property(x=>x.RowVersion).IsRowVersion();
        });
        modelBuilder.Entity<DrmPackagingAudit>(e=>
        {
            e.ToTable("DrmPackagingAudit"); e.HasKey(x=>x.Id);
            e.Property(x=>x.Action).HasMaxLength(30).IsUnicode(false);
            e.Property(x=>x.FailureCode).HasMaxLength(40).IsUnicode(false);
            e.HasIndex(x=>new {x.TenantId,x.JobId,x.CreatedUtc});
            e.HasOne<DrmPackagingJob>().WithMany().HasForeignKey(x=>new {x.TenantId,x.JobId})
                .HasPrincipalKey(x=>new {x.TenantId,x.Id}).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<DrmPackagingJob>(e=>
        {
            e.ToTable("DrmPackagingJob"); e.HasKey(x=>x.Id);
            e.HasAlternateKey(x=>new {x.TenantId,x.Id});
            e.Property(x=>x.FailureCode).HasMaxLength(40).IsUnicode(false);
            e.Property(x=>x.CleanupStatus).HasMaxLength(20).IsUnicode(false);
            e.HasIndex(x=>new {x.CleanupStatus,x.CleanupNextUtc});
            e.Property(x=>x.ProviderCode).HasMaxLength(40).IsUnicode(false);
            e.Property(x=>x.SourceSha256).HasMaxLength(64).IsUnicode(false);
            e.Property(x=>x.Scheme).HasMaxLength(10).IsUnicode(false);
            e.Property(x=>x.Status).HasMaxLength(20).IsUnicode(false);
            e.Property(x=>x.RowVersion).IsRowVersion();
            e.HasIndex(x=>new {x.TenantId,x.RequestId}).IsUnique();
            e.HasIndex(x=>new {x.Status,x.NextAttemptUtc,x.LeaseUntilUtc});
            e.HasIndex(x=>new {x.TenantId,x.Status,x.CreatedUtc});
            e.HasOne<DrmPackage>().WithMany().HasForeignKey(x=>new {x.TenantId,x.PackageId})
                .HasPrincipalKey(x=>new {x.TenantId,x.Id}).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<LibraryContent>().WithMany().HasForeignKey(x=>new {x.TenantId,x.ContentId})
                .HasPrincipalKey(x=>new {x.TenantId,x.Id}).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<DrmVerificationAudit>(e=>
        {
            e.ToTable("DrmVerificationAudit"); e.HasKey(x=>x.Id);
            e.Property(x=>x.Action).HasMaxLength(20).IsUnicode(false);
            e.Property(x=>x.FailureCode).HasMaxLength(40).IsUnicode(false);
            e.HasIndex(x=>new {x.TenantId,x.JobId,x.CreatedUtc});
            e.HasOne<DrmVerificationJob>().WithMany().HasForeignKey(x=>new {x.TenantId,x.JobId})
                .HasPrincipalKey(x=>new {x.TenantId,x.Id}).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<DrmVerificationJob>(e=>
        {
            e.ToTable("DrmVerificationJob"); e.HasKey(x=>x.Id);
            e.HasAlternateKey(x=>new {x.TenantId,x.Id});
            e.HasIndex(x=>new {x.TenantId,x.RetryOfJobId}).IsUnique().HasFilter("[RetryOfJobId] IS NOT NULL");
            e.HasOne<DrmVerificationJob>().WithMany().HasForeignKey(x=>new {x.TenantId,x.RetryOfJobId})
                .HasPrincipalKey(x=>new {x.TenantId,x.Id}).OnDelete(DeleteBehavior.Restrict);
            e.Property(x=>x.Status).HasMaxLength(20).IsUnicode(false);
            e.Property(x=>x.FailureCode).HasMaxLength(40).IsUnicode(false);
            e.Property(x=>x.PackageVersion).HasMaxLength(8).IsRequired();
            e.Property(x=>x.RowVersion).IsRowVersion();
            e.HasIndex(x=>new {x.TenantId,x.RequestId}).IsUnique();
            e.HasIndex(x=>new {x.TenantId,x.PackageId}).IsUnique().HasFilter("[Status] IN ('Queued','Processing')");
            e.HasIndex(x=>new {x.Status,x.NextAttemptUtc,x.LeaseUntilUtc});
            e.HasOne<DrmPackage>().WithMany().HasForeignKey(x=>new {x.TenantId,x.PackageId})
                .HasPrincipalKey(x=>new {x.TenantId,x.Id}).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<DrmPackage>(e=>
        {
            e.ToTable("DrmPackage"); e.HasKey(x=>x.Id);
            e.HasAlternateKey(x=>new {x.TenantId,x.Id});
            e.Property(x=>x.SourceSha256).HasMaxLength(64).IsUnicode(false);
            e.Property(x=>x.PackageSha256).HasMaxLength(64).IsUnicode(false);
            e.Property(x=>x.StructuralPackageSha256).HasMaxLength(64).IsUnicode(false);
            e.Property(x=>x.ProviderCode).HasMaxLength(40).IsUnicode(false);
            e.Property(x=>x.ProviderPackageRef).HasMaxLength(200);
            e.Property(x=>x.Scheme).HasMaxLength(10).IsUnicode(false);
            e.Property(x=>x.Status).HasMaxLength(20);
            e.Property(x=>x.RowVersion).IsRowVersion();
            e.HasIndex(x=>new {x.TenantId,x.AssetId,x.Status});
            e.HasIndex(x=>new {x.TenantId,x.ProviderCode,x.ProviderPackageRef}).IsUnique();
            e.HasOne<LibraryContent>().WithMany().HasForeignKey(x=>new {x.TenantId,x.ContentId})
                .HasPrincipalKey(x=>new {x.TenantId,x.Id}).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<DrmPolicyAudit>(e=>
        {
            e.ToTable("DrmPolicyAudit"); e.HasKey(x=>x.Id);
            e.HasIndex(x=>new {x.TenantId,x.CreatedUtc});
        });
        modelBuilder.Entity<HlsKeyVersion>(e =>
        {
            e.ToTable("HlsKeyVersion"); e.HasKey(x=>x.Version);
            e.Property(x=>x.Version).HasMaxLength(32).IsUnicode(false);
            e.Property(x=>x.Status).HasMaxLength(20);
            e.Property(x=>x.RowVersion).IsRowVersion();
            e.HasIndex(x=>x.Status).IsUnique().HasFilter("[Status]='Active'");
            e.HasIndex(x=>x.ScheduledActivationUtc).IsUnique().HasFilter("[ScheduledActivationUtc] IS NOT NULL AND [Status]='Staged'");
        });
        modelBuilder.Entity<HlsKeyLifecycleAudit>(e =>
        {
            e.ToTable("HlsKeyLifecycleAudit"); e.HasKey(x=>x.Id);
            e.Property(x=>x.Version).HasMaxLength(32).IsUnicode(false);
            e.Property(x=>x.Action).HasMaxLength(20);
            e.HasIndex(x=>new { x.Version,x.CreatedUtc });
        });
        modelBuilder.Entity<AudiencePackageAudit>(e=>
        {
            e.ToTable("AudiencePackageAudit");e.HasKey(x=>x.Id);
            e.Property(x=>x.Action).HasMaxLength(20).IsUnicode(false);
            e.HasOne<AudiencePackage>().WithMany().HasForeignKey(x=>new {x.TenantId,x.PackageId}).OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(x=>new {x.TenantId,x.PackageId,x.CreatedUtc,x.Id});
        });
        modelBuilder.Entity<AudiencePackage>(e=>
        {
            e.ToTable("AudiencePackage");e.HasKey(x=>new {x.TenantId,x.Id});
            e.Property(x=>x.Name).HasMaxLength(200);
            e.Property(x=>x.RowVersion).IsRowVersion();
        });
        modelBuilder.Entity<AudiencePackageContent>(e=>
        {
            e.ToTable("AudiencePackageContent");e.HasKey(x=>new {x.TenantId,x.PackageId,x.ContentId});
            e.HasOne<AudiencePackage>().WithMany().HasForeignKey(x=>new {x.TenantId,x.PackageId}).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<ContentRights>().WithMany().HasForeignKey(x=>new {x.TenantId,x.ContentId}).OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(x=>new {x.TenantId,x.ContentId,x.PackageId});
        });
        modelBuilder.Entity<AudiencePackageMembership>(e=>
        {
            e.ToTable("AudiencePackageMembership");e.HasKey(x=>new {x.TenantId,x.PackageId,x.UserId});
            e.HasOne<AudiencePackage>().WithMany().HasForeignKey(x=>new {x.TenantId,x.PackageId}).OnDelete(DeleteBehavior.Restrict);
            e.Property(x=>x.RowVersion).IsRowVersion();
            e.HasIndex(x=>new {x.TenantId,x.UserId,x.PackageId});
        });
        modelBuilder.Entity<ContentAccessAudit>(e=>
        {
            e.ToTable("ContentAccessAudit");e.HasKey(x=>x.Id);
            e.Property(x=>x.Action).HasMaxLength(20).IsUnicode(false);
            e.Property(x=>x.BeforeMode).HasMaxLength(20).IsUnicode(false);
            e.Property(x=>x.AfterMode).HasMaxLength(20).IsUnicode(false);
            e.HasIndex(x=>new {x.TenantId,x.ContentId,x.CreatedUtc,x.Id});
            e.HasOne<ContentRights>().WithMany().HasForeignKey(x=>new {x.TenantId,x.ContentId}).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<ContentAccessPolicy>(e=>
        {
            e.ToTable("ContentAccessPolicy");e.HasKey(x=>new {x.TenantId,x.ContentId});
            e.Property(x=>x.Mode).HasMaxLength(20).IsUnicode(false);
            e.Property(x=>x.RowVersion).IsRowVersion();
            e.HasOne<ContentRights>().WithMany().HasForeignKey(x=>new {x.TenantId,x.ContentId}).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<ContentAccessGrant>(e=>
        {
            e.ToTable("ContentAccessGrant");e.HasKey(x=>new {x.TenantId,x.ContentId,x.UserId});
            e.Property(x=>x.RowVersion).IsRowVersion();
            e.HasOne<ContentAccessPolicy>().WithMany().HasForeignKey(x=>new {x.TenantId,x.ContentId}).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<ContentRegionalRight>(e=>
        {
            e.ToTable("ContentRegionalRight"); e.HasKey(x=>new {x.TenantId,x.ContentId,x.Country});
            e.Property(x=>x.Country).HasMaxLength(2).IsUnicode(false);
            e.HasOne<ContentRights>().WithMany().HasForeignKey(x=>new {x.TenantId,x.ContentId}).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<ContentRights>(e =>
        {
            e.ToTable("ContentRights");
            e.HasKey(x => new { x.TenantId, x.ContentId });
            e.Property(x => x.RightsHolder).HasMaxLength(200);
            e.Property(x => x.LicenseReference).HasMaxLength(300);
            e.HasOne<LibraryContent>().WithMany().HasForeignKey(x => new { x.TenantId, x.ContentId })
                .HasPrincipalKey(x => new { x.TenantId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<ContentRevision>(e =>
        {
            e.ToTable("ContentRevision");
            e.HasKey(x => x.Id);
            e.Property(x => x.Action).HasMaxLength(30);
            e.Property(x => x.Note).HasMaxLength(1000);
            e.HasIndex(x => new { x.TenantId, x.ContentId, x.CreatedUtc });
            e.HasOne<LibraryContent>().WithMany().HasForeignKey(x => new { x.TenantId, x.ContentId })
                .HasPrincipalKey(x => new { x.TenantId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<PlaybackWatermarkPolicy>(e =>
        {
            e.ToTable("PlaybackWatermarkPolicy"); e.HasKey(x=>x.TenantId);
            e.Property(x=>x.RowVersion).IsRowVersion();
        });
        modelBuilder.Entity<PlaybackWatermarkAudit>(e =>
        {
            e.ToTable("PlaybackWatermarkAudit"); e.HasKey(x=>x.Id);
            e.HasIndex(x=>new { x.TenantId,x.SessionId,x.CreatedUtc });
        });
        modelBuilder.Entity<PlaybackQualityEvent>(e =>
        {
            e.ToTable("PlaybackQualityEvent");e.HasKey(x=>new {x.TenantId,x.SessionId,x.EventId});
            e.Property(x=>x.Kind).HasMaxLength(20).IsUnicode(false);
            e.Property(x=>x.ErrorCode).HasMaxLength(20).IsUnicode(false);
            e.HasOne<PlaybackSession>().WithMany().HasForeignKey(x=>new {x.TenantId,x.SessionId})
                .HasPrincipalKey(x=>new {x.TenantId,x.Id}).OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(x=>new {x.TenantId,x.ReceivedUtc});
        });
        modelBuilder.Entity<PlaybackSession>(e =>
        {
            e.ToTable("PlaybackSession"); e.HasKey(x => x.Id);
            e.Property(x=>x.DrmSystem).HasMaxLength(20).IsUnicode(false);
            e.Property(x=>x.RegionalCountry).HasMaxLength(2).IsUnicode(false);
            e.HasOne<DrmPackage>().WithMany().HasForeignKey(x=>new {x.TenantId,x.DrmPackageId}).HasPrincipalKey(x=>new {x.TenantId,x.Id}).OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(x=>new {x.TenantId,x.DrmPackageId,x.ExpiresUtc});
            e.Property(x=>x.HlsKeyVersion).HasMaxLength(32).IsUnicode(false);
            e.HasIndex(x=>new { x.HlsKeyVersion,x.ExpiresUtc });
            e.Property(x=>x.WatermarkCode).HasMaxLength(32).IsUnicode(false);
            e.HasIndex(x=>new { x.TenantId,x.WatermarkCode }).IsUnique().HasFilter("[WatermarkCode] IS NOT NULL");
            e.HasIndex(x => new { x.TenantId, x.UserId, x.ExpiresUtc });
            e.HasIndex(x => new { x.TenantId, x.CenterId, x.UserId, x.LastSeenUtc, x.Id });
            e.HasIndex(x => new { x.TenantId, x.CenterId, x.UserId, x.ContentId, x.AssetId, x.LastSeenUtc, x.Id });
            e.Property(x => x.MediaKind).HasMaxLength(20);
            e.Property(x => x.RowVersion).IsRowVersion();
            e.HasOne<LibraryContent>().WithMany().HasForeignKey(x => new { x.TenantId, x.ContentId })
                .HasPrincipalKey(x => new { x.TenantId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<Brand>(e =>
        {
            e.ToTable("Brand"); e.HasKey(x => x.Id);
            e.HasAlternateKey(x => new { x.TenantId, x.Id });
            e.HasIndex(x => new { x.TenantId, x.Slug }).IsUnique();
            e.Property(x => x.Name).HasMaxLength(200);
            e.Property(x => x.Slug).HasMaxLength(100);
        });
        modelBuilder.Entity<BrandCenter>(e =>
        {
            e.ToTable("BrandCenter"); e.HasKey(x => new { x.TenantId, x.BrandId, x.CenterId });
            e.HasOne<Brand>().WithMany().HasForeignKey(x => new { x.TenantId, x.BrandId })
                .HasPrincipalKey(x => new { x.TenantId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<LibraryContent>(e =>
        {
            e.ToTable("LibraryContent"); e.HasKey(x => x.Id);
            e.HasAlternateKey(x => new { x.TenantId, x.Id });
            e.HasIndex(x => new { x.TenantId, x.Status, x.CreatedUtc });
            e.Property(x => x.Title).HasMaxLength(300);
            e.Property(x => x.Description).HasMaxLength(4000);
            e.Property(x => x.Kind).HasMaxLength(40);
            e.Property(x => x.Structure).HasMaxLength(20);
            e.Property(x => x.MediaKind).HasMaxLength(20);
            e.Property(x => x.Language).HasMaxLength(15);
            e.Property(x => x.Status).HasMaxLength(20);
            e.Property(x => x.RowVersion).IsRowVersion();
        });
        modelBuilder.Entity<LibraryPublication>(e =>
        {
            e.ToTable("LibraryPublication"); e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.TenantId, x.CenterId, x.ContentId }).IsUnique();
            e.HasOne<LibraryContent>().WithMany().HasForeignKey(x => new { x.TenantId, x.ContentId })
                .HasPrincipalKey(x => new { x.TenantId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<LibraryRelation>(e =>
        {
            e.ToTable("LibraryRelation"); e.HasKey(x => new { x.TenantId, x.ParentId, x.ChildId });
            e.HasIndex(x => new { x.TenantId, x.ParentId, x.Position }).IsUnique();
            e.HasOne<LibraryContent>().WithMany().HasForeignKey(x => new { x.TenantId, x.ParentId })
                .HasPrincipalKey(x => new { x.TenantId, x.Id }).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<LibraryContent>().WithMany().HasForeignKey(x => new { x.TenantId, x.ChildId })
                .HasPrincipalKey(x => new { x.TenantId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        });
    }
}
