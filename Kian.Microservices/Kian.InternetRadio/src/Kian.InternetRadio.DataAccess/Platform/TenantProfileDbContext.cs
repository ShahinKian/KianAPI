using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.DataAccess.Platform;

public sealed class TenantProfileDbContext(DbContextOptions<TenantProfileDbContext> options) : DbContext(options)
{
    public DbSet<TenantProfile> Profiles => Set<TenantProfile>();

    protected override void OnModelCreating(ModelBuilder model)
    {
        model.Entity<TenantProfile>(e =>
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
