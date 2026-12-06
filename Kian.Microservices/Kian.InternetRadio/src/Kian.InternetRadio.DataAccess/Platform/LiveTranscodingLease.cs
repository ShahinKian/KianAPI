#nullable enable
namespace Kian.InternetRadio.DataAccess.Platform;

public sealed class LiveTranscodingLease
{
    public Guid Id {get;set;}=Guid.NewGuid();
    public Guid TenantId {get;set;}
    public Guid ChannelId {get;set;}
    public Guid PublisherLeaseId {get;set;}
    public Guid WorkerId {get;set;}
    public int Units {get;set;}
    public DateTimeOffset StartedUtc {get;set;}
    public DateTimeOffset ExpiresUtc {get;set;}
    public DateTimeOffset? HeartbeatUtc {get;set;}
    public string? EndReason {get;set;}
    public DateTimeOffset? EndedUtc {get;set;}
    public DateTimeOffset? SnapshotCleanedUtc {get;set;}
    public DateTimeOffset? SnapshotCleanupRetryUtc {get;set;}
    public byte[] RowVersion {get;set;}=[];
}
