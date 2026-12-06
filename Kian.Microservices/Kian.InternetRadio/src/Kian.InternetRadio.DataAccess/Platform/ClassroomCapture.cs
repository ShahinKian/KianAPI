#nullable enable
namespace Kian.InternetRadio.DataAccess.Platform;
public sealed class ClassroomCapture
{
    public Guid TenantId {get;set;}
    public Guid CourseId {get;set;}
    public Guid SessionId {get;set;}
    public Guid Id {get;set;}=Guid.NewGuid();
    public long RequestedBy {get;set;}
    public DateTimeOffset RequestedUtc {get;set;}
    public string State {get;set;}="Starting";
    public string? ProviderId {get;set;}
    public DateTimeOffset? TerminalEvidenceUtc {get;set;}
    public int? TerminalStatus {get;set;}
    public long? ReportedBytes {get;set;}
    public Guid? ImportRecordingId {get;set;}
    public DateTimeOffset? ImportReservedUtc {get;set;}
    public int AutomaticStopAttempts {get;set;}
    public DateTimeOffset? NextStopCheckUtc {get;set;}
    public DateTimeOffset UpdatedUtc {get;set;}
}
