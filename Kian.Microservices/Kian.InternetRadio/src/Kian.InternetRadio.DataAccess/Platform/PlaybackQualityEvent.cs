#nullable enable
namespace Kian.InternetRadio.DataAccess.Platform;
public sealed class PlaybackQualityEvent
{
    public Guid TenantId {get;set;}
    public Guid SessionId {get;set;}
    public Guid EventId {get;set;}
    public string Kind {get;set;}="";
    public int? DurationMilliseconds {get;set;}
    public int? BitrateKbps {get;set;}
    public int? Height {get;set;}
    public string? ErrorCode {get;set;}
    public DateTimeOffset ReceivedUtc {get;set;}
}
