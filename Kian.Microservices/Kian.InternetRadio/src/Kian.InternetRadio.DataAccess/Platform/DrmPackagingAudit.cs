#nullable enable
namespace Kian.InternetRadio.DataAccess.Platform;

public sealed class DrmPackagingAudit
{
    public Guid Id { get; set; }=Guid.NewGuid();
    public Guid TenantId { get; set; }
    public Guid JobId { get; set; }
    public string Action { get; set; }="";
    public string? FailureCode { get; set; }
    public long? ActorId { get; set; }
    public DateTimeOffset CreatedUtc { get; set; }
    public static DrmPackagingAudit Create(DrmPackagingJob job,string action,long? actor)=>new()
    {TenantId=job.TenantId,JobId=job.Id,Action=action,FailureCode=job.FailureCode,ActorId=actor,CreatedUtc=DateTimeOffset.UtcNow};
}
