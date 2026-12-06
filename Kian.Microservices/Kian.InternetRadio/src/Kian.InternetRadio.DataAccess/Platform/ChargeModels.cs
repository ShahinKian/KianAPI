#nullable enable
namespace Kian.InternetRadio.DataAccess.Platform;
public sealed class ChargeRule
{
    public Guid Id {get;set;}=Guid.NewGuid();
    public Guid TenantId {get;set;}
    public Guid PlanId {get;set;}
    public string? Country {get;set;}
    public string Currency {get;set;}="";
    public string DiscountKind {get;set;}="None";
    public decimal DiscountValue {get;set;}
    public decimal TaxPercent {get;set;}
    public DateTimeOffset StartsUtc {get;set;}
    public DateTimeOffset? EndsUtc {get;set;}
    public DateTimeOffset RecordedUtc {get;set;}
    public long ActorId {get;set;}
}
public sealed class InvoiceCharge
{
    public Guid TenantId {get;set;}
    public Guid InvoiceId {get;set;}
    public Guid? RuleId {get;set;}
    public string Currency {get;set;}="";
    public decimal Subtotal {get;set;}
    public decimal Discount {get;set;}
    public decimal Tax {get;set;}
    public decimal Total {get;set;}
    public decimal TaxPercent {get;set;}
    public string DiscountKind {get;set;}="None";
    public decimal DiscountValue {get;set;}
}
