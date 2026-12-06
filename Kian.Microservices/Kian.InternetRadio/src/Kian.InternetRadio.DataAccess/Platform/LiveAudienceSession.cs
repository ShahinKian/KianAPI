namespace Kian.InternetRadio.DataAccess.Platform;
public sealed class LiveAudienceSession
{
    public Guid Id {get;set;}=Guid.NewGuid();
    public Guid TenantId {get;set;}
    public Guid ChannelId {get;set;}
    public Guid? PublisherLeaseId {get;set;}
    public long UserId {get;set;}
    public DateTimeOffset StartedUtc {get;set;}
    public DateTimeOffset ExpiresUtc {get;set;}
    public DateTimeOffset? EndedUtc {get;set;}
    public byte[] RowVersion {get;set;}=[];
}
