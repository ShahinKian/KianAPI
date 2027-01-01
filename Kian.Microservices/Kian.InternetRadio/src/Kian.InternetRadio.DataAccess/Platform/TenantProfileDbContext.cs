using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.DataAccess.Platform;

public sealed class TenantProfileDbContext(DbContextOptions<TenantProfileDbContext> options) : DbContext(options)
{
    public DbSet<PlaybackPreference> PlaybackPreferences => Set<PlaybackPreference>();
    public DbSet<UserLocalePreference> UserLocalePreferences => Set<UserLocalePreference>();
    public DbSet<TenantLocalization> Localizations => Set<TenantLocalization>();
    public DbSet<TenantLocale> Locales => Set<TenantLocale>();
    public DbSet<TenantProfile> Profiles => Set<TenantProfile>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<PlaybackPreference>(e=>
        {
            e.ToTable("PlaybackPreference");
            e.HasKey(x=>new {x.TenantId,x.UserId});
            e.Property(x=>x.AudioCulture).HasMaxLength(64).IsUnicode(false);
            e.Property(x=>x.SubtitleCulture).HasMaxLength(64).IsUnicode(false);
            e.Property(x=>x.SubtitleMode).HasMaxLength(20).IsUnicode(false);
            e.Property(x=>x.RowVersion).IsRowVersion();
        });
        modelBuilder.Entity<UserLocalePreference>(e=>
        {
            e.ToTable("UserLocalePreference");
            e.HasKey(x=>new {x.TenantId,x.UserId});
            e.Property(x=>x.Culture).HasMaxLength(64).IsUnicode(false);
            e.Property(x=>x.RowVersion).IsRowVersion();
        });
        modelBuilder.Entity<TenantLocalization>(e=>
        {
            e.ToTable("TenantLocalization"); e.HasKey(x=>x.TenantId);
            e.Property(x=>x.DefaultCulture).HasMaxLength(64).IsUnicode(false);
            e.Property(x=>x.TimeZoneId).HasMaxLength(100);
            e.Property(x=>x.Currency).HasMaxLength(3).IsUnicode(false);
            e.Property(x=>x.Calendar).HasMaxLength(20).IsUnicode(false);
            e.Property(x=>x.RowVersion).IsRowVersion();
        });
        modelBuilder.Entity<TenantLocale>(e=>
        {
            e.ToTable("TenantLocale"); e.HasKey(x=>new {x.TenantId,x.Culture});
            e.Property(x=>x.Culture).HasMaxLength(64).IsUnicode(false);
            e.HasOne<TenantLocalization>().WithMany().HasForeignKey(x=>x.TenantId).OnDelete(DeleteBehavior.Cascade);
        });
        modelBuilder.Entity<TenantProfile>(e =>
        {
            e.ToTable("TenantProfile");
            e.HasKey(x => x.TenantId);
            e.Property(x => x.CustomerType).HasMaxLength(20);
            e.Property(x => x.LegalName).HasMaxLength(200);
            e.Property(x => x.RegistrationNumber).HasMaxLength(100);
            e.Property(x => x.ContactEmail).HasMaxLength(254);
            e.Property(x => x.ContactPhone).HasMaxLength(50);
            e.Property(x => x.BillingAddress).HasMaxLength(1000);
            e.Property(x => x.TimeZoneId).HasMaxLength(100);
            e.Property(x => x.Locale).HasMaxLength(20);
            e.Property(x => x.RowVersion).IsRowVersion();
        });
    }
}
