#nullable enable
namespace Kian.InternetRadio.DataAccess.Platform;
public sealed class ClassroomPresenceEvent
{
    public Guid TenantId {get;set;}
    public Guid CourseId {get;set;}
    public Guid SessionId {get;set;}
    public long UserId {get;set;}
    public string EventId {get;set;}="";
    public string ParticipantSid {get;set;}="";
    public string Kind {get;set;}="";
    public DateTimeOffset OccurredUtc {get;set;}
    public DateTimeOffset ReceivedUtc {get;set;}
}
