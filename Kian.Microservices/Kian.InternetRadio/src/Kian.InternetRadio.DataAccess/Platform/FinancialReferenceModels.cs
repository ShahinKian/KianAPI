#nullable enable
namespace Kian.InternetRadio.DataAccess.Platform;
public sealed class InvoicePriceSnapshot
{
    public Guid TenantId {get;set;}
    public Guid InvoiceId {get;set;}
    public Guid PlanId {get;set;}
    public Guid? RegionalPriceId {get;set;}
    public string? Country {get;set;}
    public string Currency {get;set;}="";
    public decimal MonthlyPrice {get;set;}
    public int Months {get;set;}
    public decimal Total {get;set;}
    public DateTimeOffset RecordedUtc {get;set;}
    public long ActorId {get;set;}
}
public sealed class ExchangeRate
{
    public Guid Id {get;set;}=Guid.NewGuid();
    public string BaseCurrency {get;set;}="";
    public string QuoteCurrency {get;set;}="";
    public decimal Rate {get;set;}
    public string Source {get;set;}="";
    public DateTimeOffset EffectiveUtc {get;set;}
    public DateTimeOffset RecordedUtc {get;set;}
    public long ActorId {get;set;}
}
