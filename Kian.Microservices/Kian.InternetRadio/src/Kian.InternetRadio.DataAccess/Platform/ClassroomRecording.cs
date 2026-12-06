#nullable enable
namespace Kian.InternetRadio.DataAccess.Platform;
public sealed class ClassroomRecording
{
    public Guid TenantId {get;set;}
    public Guid CourseId {get;set;}
    public Guid SessionId {get;set;}
    public Guid Id {get;set;}=Guid.NewGuid();
    public Guid ContentId {get;set;}
    public long RequestedBy {get;set;}
    public DateTimeOffset RequestedUtc {get;set;}
    public DateTimeOffset RetainUntilUtc {get;set;}
    public string Status {get;set;}="Requested";
    public Guid? AssetId {get;set;}
    public DateTimeOffset? ReviewedUtc {get;set;}
    public long? ReviewedBy {get;set;}
    public byte[] RowVersion {get;set;}=[];
}
