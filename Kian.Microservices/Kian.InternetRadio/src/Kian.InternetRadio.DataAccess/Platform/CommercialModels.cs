namespace Kian.InternetRadio.DataAccess.Platform;

public sealed class ServicePlan
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "";
    public string Currency { get; set; } = "IRR";
    public decimal MonthlyPrice { get; set; }
    public long StorageLimitBytes { get; set; }
    public int CenterLimit { get; set; }
    public int ConcurrentSessions { get; set; }
    public bool Active { get; set; } = true;
}

public sealed class TenantSubscription
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TenantId { get; set; }
    public Guid PlanId { get; set; }
    public DateTimeOffset StartsUtc { get; set; }
    public DateTimeOffset EndsUtc { get; set; }
    public decimal AgreedPrice { get; set; }
    public string Currency { get; set; } = "IRR";
    public string Status { get; set; } = "Active";
}

public sealed class TenantInvoice
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TenantId { get; set; }
    public Guid SubscriptionId { get; set; }
    public decimal Amount { get; set; }
    public string Currency { get; set; } = "IRR";
    public string Status { get; set; } = "Issued";
    public DateTimeOffset IssuedUtc { get; set; }
    public DateTimeOffset DueUtc { get; set; }
}

public sealed class InvoicePayment
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid InvoiceId { get; set; }
    public Guid TenantId { get; set; }
    public decimal Amount { get; set; }
    public string Currency { get; set; } = "IRR";
    public string Reference { get; set; } = "";
    public DateTimeOffset RecordedUtc { get; set; }
    public long RecordedByUserId { get; set; }
}
