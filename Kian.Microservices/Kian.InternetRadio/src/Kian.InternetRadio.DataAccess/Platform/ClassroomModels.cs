#nullable enable
namespace Kian.InternetRadio.DataAccess.Platform;
public sealed class ClassroomSession
{
    public Guid TenantId {get;set;}
    public Guid CourseId {get;set;}
    public Guid Id {get;set;}=Guid.NewGuid();
    public string Title {get;set;}="";
    public string Culture {get;set;}="";
    public string Mode {get;set;}="";
    public string? Venue {get;set;}
    public DateTimeOffset StartsUtc {get;set;}
    public DateTimeOffset EndsUtc {get;set;}
    public int Capacity {get;set;}
    public string Status {get;set;}="Scheduled";
    public byte[] RowVersion {get;set;}=[];
}
public sealed class ClassroomSeat
{
    public Guid TenantId {get;set;}
    public Guid CourseId {get;set;}
    public Guid SessionId {get;set;}
    public long UserId {get;set;}
    public DateTimeOffset ReservedUtc {get;set;}
}
public sealed class ClassroomAttendance
{
    public Guid TenantId {get;set;}
    public Guid CourseId {get;set;}
    public Guid SessionId {get;set;}
    public long UserId {get;set;}
    public bool Present {get;set;}
    public long RecordedBy {get;set;}
    public DateTimeOffset RecordedUtc {get;set;}
    public byte[] RowVersion {get;set;}=[];
}

public sealed class ClassroomLiveLink
{
    public Guid TenantId {get;set;}
    public Guid CourseId {get;set;}
    public Guid SessionId {get;set;}
    public Guid ChannelId {get;set;}
}
