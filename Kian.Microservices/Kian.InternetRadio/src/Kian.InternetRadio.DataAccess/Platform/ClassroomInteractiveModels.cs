#nullable enable
namespace Kian.InternetRadio.DataAccess.Platform;
public sealed class ClassroomInteractivePolicy
{
    public Guid TenantId {get;set;}
    public Guid CourseId {get;set;}
    public Guid SessionId {get;set;}
    public bool Enabled {get;set;}
    public bool StudentPublish {get;set;}
    public byte[] RowVersion {get;set;}=[];
}
public sealed class ClassroomParticipation
{
    public Guid TenantId {get;set;}
    public Guid CourseId {get;set;}
    public Guid SessionId {get;set;}
    public long UserId {get;set;}
    public DateTimeOffset FirstGrantUtc {get;set;}
    public DateTimeOffset LastGrantUtc {get;set;}
    public bool HandRaised {get;set;}
    public DateTimeOffset? RevokedUtc {get;set;}
    public DateTimeOffset? RuntimeCheckUtc {get;set;}
    public bool IssuedHost {get;set;}
    public bool IssuedPublish {get;set;}
}
