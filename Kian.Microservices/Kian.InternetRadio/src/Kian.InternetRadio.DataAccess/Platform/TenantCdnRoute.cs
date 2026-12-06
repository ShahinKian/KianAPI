namespace Kian.InternetRadio.DataAccess.Platform;
public sealed class TenantCdnRoute
{
    public Guid TenantId {get;set;}
    public string Country {get;set;}="";
    public string EdgeCode {get;set;}="";
    public int Priority {get;set;}
    public bool Enabled {get;set;}
    public long ActorId {get;set;}
    public DateTimeOffset UpdatedUtc {get;set;}
    public byte[] RowVersion {get;set;}=[];
}
