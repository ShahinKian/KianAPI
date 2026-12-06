using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.DataAccess.Platform;

public sealed class CommercialDbContext(DbContextOptions<CommercialDbContext> options) : DbContext(options)
{
    public DbSet<PaymentIntent> PaymentIntents => Set<PaymentIntent>();
    public DbSet<TenantMarket> Markets => Set<TenantMarket>();
    public DbSet<PromotionCoupon> Coupons => Set<PromotionCoupon>();
    public DbSet<CouponRedemption> CouponRedemptions => Set<CouponRedemption>();
    public DbSet<ChargeRule> ChargeRules => Set<ChargeRule>();
    public DbSet<InvoiceCharge> InvoiceCharges => Set<InvoiceCharge>();
    public DbSet<InvoicePriceSnapshot> PriceSnapshots => Set<InvoicePriceSnapshot>();
    public DbSet<ExchangeRate> ExchangeRates => Set<ExchangeRate>();
    public DbSet<RegionalPlanPrice> RegionalPrices => Set<RegionalPlanPrice>();
    public DbSet<ServicePlan> Plans => Set<ServicePlan>();
    public DbSet<TenantSubscription> Subscriptions => Set<TenantSubscription>();
    public DbSet<TenantInvoice> Invoices => Set<TenantInvoice>();
    public DbSet<InvoicePayment> Payments => Set<InvoicePayment>();

    protected override void OnModelCreating(ModelBuilder model)
    {
        model.Entity<PaymentIntent>(e=>
        {
            e.ToTable("PaymentIntent"); e.HasKey(x=>new {x.TenantId,x.Id});
            e.Property(x=>x.Provider).HasMaxLength(40).IsUnicode(false);
            e.Property(x=>x.Currency).HasMaxLength(3).IsUnicode(false);
            e.Property(x=>x.Status).HasMaxLength(20).IsUnicode(false);
            e.Property(x=>x.Amount).HasPrecision(19,4);
            e.Property(x=>x.RowVersion).IsRowVersion();
            e.HasIndex(x=>new {x.TenantId,x.InvoiceId}).IsUnique().HasFilter("[Status]='Pending'");
            e.HasOne<TenantInvoice>().WithMany().HasForeignKey(x=>new {x.TenantId,x.InvoiceId})
                .HasPrincipalKey(x=>new {x.TenantId,x.Id}).OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<TenantMarket>(e=>
        {
            e.ToTable("TenantMarket"); e.HasKey(x=>new {x.TenantId,x.Country,x.Currency});
            e.Property(x=>x.Country).HasMaxLength(2).IsUnicode(false);
            e.Property(x=>x.Currency).HasMaxLength(3).IsUnicode(false);
            e.Property(x=>x.Reference).HasMaxLength(150);
            e.Property(x=>x.RowVersion).IsRowVersion();
        });
        model.Entity<PromotionCoupon>(e=>
        {
            e.ToTable("PromotionCoupon"); e.HasKey(x=>x.Id); e.HasAlternateKey(x=>new {x.TenantId,x.Id});
            e.Property(x=>x.Code).HasMaxLength(40).IsUnicode(false);
            e.Property(x=>x.RowVersion).IsRowVersion();
            e.HasIndex(x=>new {x.TenantId,x.Code}).IsUnique();
            e.HasOne<ChargeRule>().WithMany().HasForeignKey(x=>new {x.TenantId,x.RuleId})
                .HasPrincipalKey(x=>new {x.TenantId,x.Id}).OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<CouponRedemption>(e=>
        {
            e.ToTable("CouponRedemption"); e.HasKey(x=>new {x.TenantId,x.InvoiceId});
            e.HasIndex(x=>new {x.TenantId,x.CouponId,x.RecordedUtc});
            e.HasOne<PromotionCoupon>().WithMany().HasForeignKey(x=>new {x.TenantId,x.CouponId})
                .HasPrincipalKey(x=>new {x.TenantId,x.Id}).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<TenantInvoice>().WithMany().HasForeignKey(x=>new {x.TenantId,x.InvoiceId})
                .HasPrincipalKey(x=>new {x.TenantId,x.Id}).OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<ChargeRule>(e=>
        {
            e.ToTable("ChargeRule"); e.HasKey(x=>x.Id); e.HasAlternateKey(x=>new {x.TenantId,x.Id});
            e.Property(x=>x.Country).HasMaxLength(2).IsUnicode(false);
            e.Property(x=>x.Currency).HasMaxLength(3).IsUnicode(false);
            e.Property(x=>x.DiscountKind).HasMaxLength(10).IsUnicode(false);
            e.Property(x=>x.DiscountValue).HasPrecision(19,4);
            e.Property(x=>x.TaxPercent).HasPrecision(7,4);
            e.HasIndex(x=>new {x.TenantId,x.PlanId,x.StartsUtc});
            e.HasOne<ServicePlan>().WithMany().HasForeignKey(x=>x.PlanId).OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<InvoiceCharge>(e=>
        {
            e.ToTable("InvoiceCharge"); e.HasKey(x=>new {x.TenantId,x.InvoiceId});
            e.Property(x=>x.Currency).HasMaxLength(3).IsUnicode(false);
            e.Property(x=>x.DiscountKind).HasMaxLength(10).IsUnicode(false);
            e.Property(x=>x.DiscountValue).HasPrecision(19,4);
            e.Property(x=>x.TaxPercent).HasPrecision(7,4);
            e.Property(x=>x.Subtotal).HasPrecision(19,4);
            e.Property(x=>x.Discount).HasPrecision(19,4);
            e.Property(x=>x.Tax).HasPrecision(19,4);
            e.Property(x=>x.Total).HasPrecision(19,4);
            e.HasOne<TenantInvoice>().WithMany().HasForeignKey(x=>new {x.TenantId,x.InvoiceId})
                .HasPrincipalKey(x=>new {x.TenantId,x.Id}).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<ChargeRule>().WithMany().HasForeignKey(x=>new {x.TenantId,x.RuleId})
                .HasPrincipalKey(x=>new {x.TenantId,x.Id}).OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<InvoicePriceSnapshot>(e=>
        {
            e.ToTable("InvoicePriceSnapshot"); e.HasKey(x=>new {x.TenantId,x.InvoiceId});
            e.Property(x=>x.Country).HasMaxLength(2).IsUnicode(false);
            e.Property(x=>x.Currency).HasMaxLength(3).IsUnicode(false);
            e.Property(x=>x.MonthlyPrice).HasPrecision(19,4);
            e.Property(x=>x.Total).HasPrecision(19,4);
            e.HasOne<TenantInvoice>().WithMany().HasForeignKey(x=>new {x.TenantId,x.InvoiceId})
                .HasPrincipalKey(x=>new {x.TenantId,x.Id}).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<ServicePlan>().WithMany().HasForeignKey(x=>x.PlanId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<RegionalPlanPrice>().WithMany().HasForeignKey(x=>x.RegionalPriceId).OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<ExchangeRate>(e=>
        {
            e.ToTable("ExchangeRate"); e.HasKey(x=>x.Id);
            e.Property(x=>x.BaseCurrency).HasMaxLength(3).IsUnicode(false);
            e.Property(x=>x.QuoteCurrency).HasMaxLength(3).IsUnicode(false);
            e.Property(x=>x.Rate).HasPrecision(28,12);
            e.Property(x=>x.Source).HasMaxLength(100);
            e.HasIndex(x=>new {x.BaseCurrency,x.QuoteCurrency,x.Source,x.EffectiveUtc}).IsUnique();
        });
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
