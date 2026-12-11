#nullable enable
namespace Kian.InternetRadio.DataAccess.Platform;
public sealed class LivePublisherLease
{
    public Guid Id {get;set;}=Guid.NewGuid();
    public Guid TenantId {get;set;}
    public Guid ChannelId {get;set;}
    public Guid SourceId {get;set;}
    public Guid CredentialId {get;set;}
    public DateTimeOffset? LastReadyUtc {get;set;}
    public Guid? ConnectionId {get;set;}
    public long EngineActorId {get;set;}
    public DateTimeOffset StartedUtc {get;set;}
    public DateTimeOffset ExpiresUtc {get;set;}
    public DateTimeOffset? EndedUtc {get;set;}
    public string? EndReason {get;set;}
    public byte[] RowVersion {get;set;}=[];
}
