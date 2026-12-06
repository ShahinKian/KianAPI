#nullable enable
namespace Kian.InternetRadio.DataAccess.Platform;
public sealed class ContentAccessPolicy
{
    public Guid TenantId {get;set;}
    public Guid ContentId {get;set;}
    public string Mode {get;set;}="Free";
    public byte[] RowVersion {get;set;}=[];
}
public sealed class ContentAccessGrant
{
    public Guid TenantId {get;set;}
    public Guid ContentId {get;set;}
    public long UserId {get;set;}
    public DateTimeOffset StartsUtc {get;set;}
    public DateTimeOffset EndsUtc {get;set;}
    public long ActorId {get;set;}
    public byte[] RowVersion {get;set;}=[];
}
