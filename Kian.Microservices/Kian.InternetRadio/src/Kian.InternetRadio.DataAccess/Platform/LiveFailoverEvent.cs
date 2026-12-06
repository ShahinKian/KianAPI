#nullable enable
namespace Kian.InternetRadio.DataAccess.Platform;
public sealed class LiveFailoverEvent
{
    public Guid Id {get;set;}=Guid.NewGuid();
    public Guid TenantId {get;set;}
    public Guid ChannelId {get;set;}
    public Guid PublisherLeaseId {get;set;}
    public Guid? PreviousPublisherLeaseId {get;set;}
    public Guid SourceId {get;set;}
    public Guid? PreviousSourceId {get;set;}
    public string Kind {get;set;}="";
    public DateTimeOffset OccurredUtc {get;set;}
}
