using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.DataAccess.Platform;

public sealed class PortalDbContext(DbContextOptions<PortalDbContext> options) : DbContext(options)
{
    public DbSet<TenantPortal> Portals => Set<TenantPortal>();
    public DbSet<PortalDomain> Domains => Set<PortalDomain>();
    public DbSet<PortalPage> Pages => Set<PortalPage>();
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<TenantPortal>(e =>
        {
            e.ToTable("TenantPortal"); e.HasKey(x => x.TenantId); e.Property(x => x.Title).HasMaxLength(200);
            e.Property(x => x.LogoKey).HasMaxLength(500); e.Property(x => x.SeoDescription).HasMaxLength(500);
            e.Property(x => x.RowVersion).IsRowVersion();
        });
        modelBuilder.Entity<PortalDomain>(e =>
        {
            e.ToTable("PortalDomain"); e.HasKey(x => x.Id); e.HasIndex(x => x.Host).IsUnique(); e.Property(x => x.Host).HasMaxLength(253);
            e.HasOne<TenantPortal>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<PortalPage>(e =>
        {
            e.ToTable("PortalPage"); e.HasKey(x => x.Id); e.HasIndex(x => new { x.TenantId, x.Slug }).IsUnique();
            e.Property(x => x.Slug).HasMaxLength(100); e.Property(x => x.Title).HasMaxLength(200);
            e.HasOne<TenantPortal>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        });
    }
}
