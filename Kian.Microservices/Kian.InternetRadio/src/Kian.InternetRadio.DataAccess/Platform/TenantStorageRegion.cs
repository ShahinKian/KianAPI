namespace Kian.InternetRadio.DataAccess.Platform;
public sealed class TenantStorageRegion
{
    public Guid TenantId {get;set;}
    public string Country {get;set;}="";
    public DateTimeOffset UpdatedUtc {get;set;}
    public long ActorId {get;set;}
    public byte[] RowVersion {get;set;}=[];
}
