namespace Kian.InternetRadio.DataAccess.Platform;
public sealed class PaymentIntent
{
    public Guid TenantId {get;set;}
    public Guid Id {get;set;}
    public Guid InvoiceId {get;set;}
    public string Provider {get;set;}="";
    public string Currency {get;set;}="";
    public decimal Amount {get;set;}
    public string Status {get;set;}="Pending";
    public DateTimeOffset CreatedUtc {get;set;}
    public DateTimeOffset ExpiresUtc {get;set;}
    public long ActorId {get;set;}
    public DateTimeOffset? CancelledUtc {get;set;}
    public long? CancelledBy {get;set;}
    public byte[] RowVersion {get;set;}=[];
}
