namespace Kian.InternetRadio.DataAccess.Platform;
public sealed class TenantMarket
{
    public Guid TenantId {get;set;}
    public string Country {get;set;}="";
    public string Currency {get;set;}="";
    public bool Enabled {get;set;}
    public bool AllowBasePrice {get;set;}
    public string Reference {get;set;}="";
    public long ActorId {get;set;}
    public DateTimeOffset UpdatedUtc {get;set;}
    public byte[] RowVersion {get;set;}=[];
}
