#nullable enable
namespace Kian.InternetRadio.DataAccess.Platform;
public sealed class PromotionCoupon
{
    public Guid Id {get;set;}=Guid.NewGuid();
    public Guid TenantId {get;set;}
    public Guid RuleId {get;set;}
    public string Code {get;set;}="";
    public int MaxUses {get;set;}
    public int UsedCount {get;set;}
    public bool Enabled {get;set;}=true;
    public DateTimeOffset StartsUtc {get;set;}
    public DateTimeOffset EndsUtc {get;set;}
    public DateTimeOffset RecordedUtc {get;set;}
    public long ActorId {get;set;}
    public byte[] RowVersion {get;set;}=[];
}
public sealed class CouponRedemption
{
    public Guid TenantId {get;set;}
    public Guid InvoiceId {get;set;}
    public Guid CouponId {get;set;}
    public long ActorId {get;set;}
    public DateTimeOffset RecordedUtc {get;set;}
}
