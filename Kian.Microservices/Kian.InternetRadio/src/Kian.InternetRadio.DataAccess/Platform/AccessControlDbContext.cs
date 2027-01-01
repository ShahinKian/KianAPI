using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.DataAccess.Platform;

public sealed class AccessControlDbContext(DbContextOptions<AccessControlDbContext> options) : DbContext(options)
{
    public DbSet<TenantAccessRole> Roles => Set<TenantAccessRole>();
    public DbSet<TenantRolePermission> Permissions => Set<TenantRolePermission>();
    public DbSet<TenantRoleAssignment> Assignments => Set<TenantRoleAssignment>();
    public DbSet<TenantSecurityAudit> Audit => Set<TenantSecurityAudit>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<TenantAccessRole>(e =>
        {
            e.ToTable("TenantAccessRole");
            e.HasKey(x => x.Id);
            e.HasAlternateKey(x => new { x.TenantId, x.Id });
            e.HasIndex(x => new { x.TenantId, x.NormalizedName }).IsUnique();
            e.Property(x => x.Name).HasMaxLength(100);
            e.Property(x => x.NormalizedName).HasMaxLength(100);
        });
        modelBuilder.Entity<TenantRolePermission>(e =>
        {
            e.ToTable("TenantRolePermission");
            e.HasKey(x => new { x.TenantId, x.RoleId, x.Permission });
            e.Property(x => x.Permission).HasMaxLength(100);
            e.HasOne<TenantAccessRole>().WithMany(x => x.Permissions)
                .HasForeignKey(x => new { x.TenantId, x.RoleId })
                .HasPrincipalKey(x => new { x.TenantId, x.Id }).OnDelete(DeleteBehavior.Cascade);
        });
        modelBuilder.Entity<TenantRoleAssignment>(e =>
        {
            e.ToTable("TenantRoleAssignment");
            e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.TenantId, x.UserId, x.MembershipId, x.RoleId, x.CenterId }).IsUnique().HasFilter(null);
            e.HasOne<TenantAccessRole>().WithMany()
                .HasForeignKey(x => new { x.TenantId, x.RoleId })
                .HasPrincipalKey(x => new { x.TenantId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<TenantSecurityAudit>(e =>
        {
            e.ToTable("TenantSecurityAudit");
            e.HasKey(x => x.Id);
            e.Property(x => x.Action).HasMaxLength(100);
            e.HasIndex(x => new { x.TenantId, x.CreatedUtc });
        });
    }
}
