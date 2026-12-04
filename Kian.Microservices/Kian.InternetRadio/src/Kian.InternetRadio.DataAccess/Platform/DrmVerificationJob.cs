#nullable enable
namespace Kian.InternetRadio.DataAccess.Platform;
public sealed class DrmVerificationJob
{
    public Guid Id {get;set;}=Guid.NewGuid();
    public Guid TenantId {get;set;}
    public Guid PackageId {get;set;}
    public Guid RequestId {get;set;}
    public Guid? RetryOfJobId {get;set;}
    public int RetryDepth {get;set;}
    public byte[] PackageVersion {get;set;}=[];
    public long ActorId {get;set;}
    public string Status {get;set;}="Queued";
    public string? FailureCode {get;set;}
    public int Attempts {get;set;}
    public int FetchedArtifacts {get;set;}
    public int TotalArtifacts {get;set;}
    public Guid? LeaseId {get;set;}
    public DateTimeOffset? LeaseUntilUtc {get;set;}
    public DateTimeOffset? NextAttemptUtc {get;set;}
    public DateTimeOffset CreatedUtc {get;set;}
    public DateTimeOffset UpdatedUtc {get;set;}
    public byte[] RowVersion {get;set;}=[];
}

public sealed class DrmVerificationAudit
{
    public Guid Id {get;set;}=Guid.NewGuid();
    public Guid TenantId {get;set;}
    public Guid JobId {get;set;}
    public string Action {get;set;}="";
    public long ActorId {get;set;}
    public int Attempt {get;set;}
    public string? FailureCode {get;set;}
    public DateTimeOffset CreatedUtc {get;set;}
    public static DrmVerificationAudit Create(DrmVerificationJob job,string action,long actor)=>new()
    {TenantId=job.TenantId,JobId=job.Id,Action=action,ActorId=actor,Attempt=job.Attempts,
        FailureCode=job.FailureCode,CreatedUtc=DateTimeOffset.UtcNow};
}
