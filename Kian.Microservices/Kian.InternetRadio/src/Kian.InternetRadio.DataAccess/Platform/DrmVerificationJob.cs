#nullable enable
namespace Kian.InternetRadio.DataAccess.Platform;
public sealed class DrmVerificationJob
{
    public Guid Id {get;set;}=Guid.NewGuid();
    public Guid TenantId {get;set;}
    public Guid PackageId {get;set;}
    public Guid RequestId {get;set;}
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
