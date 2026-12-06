using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.DataAccess.Platform;

public sealed class CommercialDbContext(DbContextOptions<CommercialDbContext> options) : DbContext(options)
{
    public DbSet<RegionalPlanPrice> RegionalPrices => Set<RegionalPlanPrice>();
    public DbSet<ServicePlan> Plans => Set<ServicePlan>();
    public DbSet<TenantSubscription> Subscriptions => Set<TenantSubscription>();
    public DbSet<TenantInvoice> Invoices => Set<TenantInvoice>();
    public DbSet<InvoicePayment> Payments => Set<InvoicePayment>();

    protected override void OnModelCreating(ModelBuilder model)
    {
        model.Entity<RegionalPlanPrice>(e=>
        {
            e.ToTable("RegionalPlanPrice"); e.HasKey(x=>x.Id);
            e.Property(x=>x.Country).HasMaxLength(2).IsUnicode(false);
            e.Property(x=>x.Currency).HasMaxLength(3).IsUnicode(false);
            e.Property(x=>x.MonthlyPrice).HasPrecision(19,4);
            e.HasIndex(x=>new {x.PlanId,x.Country,x.Currency,x.StartsUtc}).IsUnique();
            e.HasOne<ServicePlan>().WithMany().HasForeignKey(x=>x.PlanId).OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<ServicePlan>(e =>
        {
            e.ToTable("ServicePlan"); e.HasKey(x => x.Id);
            e.Property(x => x.Name).HasMaxLength(200);
            e.Property(x => x.Currency).HasMaxLength(3);
            e.Property(x => x.MonthlyPrice).HasPrecision(19,4);
        });
        model.Entity<TenantSubscription>(e =>
        {
            e.ToTable("TenantSubscription"); e.HasKey(x => x.Id);
            e.HasAlternateKey(x => new { x.TenantId, x.Id });
            e.HasIndex(x => new { x.TenantId, x.StartsUtc, x.EndsUtc });
            e.Property(x => x.AgreedPrice).HasPrecision(19,4);
            e.Property(x => x.Currency).HasMaxLength(3);
            e.Property(x => x.Status).HasMaxLength(20);
            e.HasOne<ServicePlan>().WithMany().HasForeignKey(x => x.PlanId).OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<TenantInvoice>(e =>
        {
            e.ToTable("TenantInvoice"); e.HasKey(x => x.Id);
            e.HasAlternateKey(x => new { x.TenantId, x.Id });
            e.HasIndex(x => new { x.TenantId, x.SubscriptionId }).IsUnique();
            e.Property(x => x.Amount).HasPrecision(19,4);
            e.Property(x => x.Currency).HasMaxLength(3);
            e.Property(x => x.Status).HasMaxLength(20);
            e.HasOne<TenantSubscription>().WithMany().HasForeignKey(x => new { x.TenantId, x.SubscriptionId })
                .HasPrincipalKey(x => new { x.TenantId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<InvoicePayment>(e =>
        {
            e.ToTable("InvoicePayment"); e.HasKey(x => x.Id);
            e.HasIndex(x => x.Reference).IsUnique();
            e.Property(x => x.Amount).HasPrecision(19,4);
            e.Property(x => x.Currency).HasMaxLength(3);
            e.Property(x => x.Reference).HasMaxLength(150);
            e.HasOne<TenantInvoice>().WithMany().HasForeignKey(x => new { x.TenantId, x.InvoiceId })
                .HasPrincipalKey(x => new { x.TenantId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        });
    }
}
