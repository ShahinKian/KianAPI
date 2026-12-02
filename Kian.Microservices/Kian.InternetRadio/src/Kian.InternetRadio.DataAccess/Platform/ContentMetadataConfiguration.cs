using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.DataAccess.Platform;

internal static class ContentMetadataConfiguration
{
    public static void Configure(ModelBuilder model)
    {
        model.Entity<ContentCategory>(e =>
        {
            e.ToTable("ContentCategory"); e.HasKey(x => x.Id);
            e.HasAlternateKey(x => new { x.TenantId, x.Id });
            e.HasIndex(x => new { x.TenantId, x.Slug }).IsUnique();
            e.Property(x => x.Name).HasMaxLength(200);
            e.Property(x => x.Slug).HasMaxLength(100);
            e.HasOne<ContentCategory>().WithMany().HasForeignKey(x => new { x.TenantId, x.ParentId })
                .HasPrincipalKey(x => new { x.TenantId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<ContentCategoryLink>(e =>
        {
            e.ToTable("ContentCategoryLink"); e.HasKey(x => new { x.TenantId, x.ContentId, x.CategoryId });
            e.HasOne<LibraryContent>().WithMany().HasForeignKey(x => new { x.TenantId, x.ContentId })
                .HasPrincipalKey(x => new { x.TenantId, x.Id }).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<ContentCategory>().WithMany().HasForeignKey(x => new { x.TenantId, x.CategoryId })
                .HasPrincipalKey(x => new { x.TenantId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<ContentPerson>(e =>
        {
            e.ToTable("ContentPerson"); e.HasKey(x => x.Id);
            e.HasAlternateKey(x => new { x.TenantId, x.Id });
            e.HasIndex(x => new { x.TenantId, x.Name });
            e.Property(x => x.Name).HasMaxLength(200); e.Property(x => x.Biography).HasMaxLength(2000);
        });
        model.Entity<ContentCredit>(e =>
        {
            e.ToTable("ContentCredit"); e.HasKey(x => new { x.TenantId, x.ContentId, x.PersonId, x.Role });
            e.Property(x => x.Role).HasMaxLength(80);
            e.HasOne<LibraryContent>().WithMany().HasForeignKey(x => new { x.TenantId, x.ContentId })
                .HasPrincipalKey(x => new { x.TenantId, x.Id }).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<ContentPerson>().WithMany().HasForeignKey(x => new { x.TenantId, x.PersonId })
                .HasPrincipalKey(x => new { x.TenantId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<ContentKeyword>(e =>
        {
            e.ToTable("ContentKeyword"); e.HasKey(x => new { x.TenantId, x.ContentId, x.Value });
            e.Property(x => x.Value).HasMaxLength(100);
            e.HasOne<LibraryContent>().WithMany().HasForeignKey(x => new { x.TenantId, x.ContentId })
                .HasPrincipalKey(x => new { x.TenantId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        });
    }
}
