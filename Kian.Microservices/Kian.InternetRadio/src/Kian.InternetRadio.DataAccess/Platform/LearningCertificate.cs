#nullable enable
namespace Kian.InternetRadio.DataAccess.Platform;
public sealed class LearningCertificate
{
    public Guid TenantId {get;set;}
    public Guid Id {get;set;}=Guid.NewGuid();
    public Guid CourseId {get;set;}
    public long UserId {get;set;}
    public string CourseTitle {get;set;}="";
    public string Culture {get;set;}="";
    public DateTimeOffset CompletedUtc {get;set;}
    public DateTimeOffset IssuedUtc {get;set;}
    public long IssuedBy {get;set;}
    public DateTimeOffset? RevokedUtc {get;set;}
    public long? RevokedBy {get;set;}
    public string? RevocationReason {get;set;}
}
