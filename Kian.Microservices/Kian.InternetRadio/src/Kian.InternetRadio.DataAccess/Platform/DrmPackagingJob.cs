#nullable enable
namespace Kian.InternetRadio.DataAccess.Platform;

public sealed class DrmPackagingJob
{
    public Guid Id { get; set; }=Guid.NewGuid();
    public Guid TenantId { get; set; }
    public Guid RequestId { get; set; }
    public Guid ContentId { get; set; }
    public Guid AssetId { get; set; }
    public Guid? PackageId { get; set; }
    public string ProviderCode { get; set; }="";
    public string SourceSha256 { get; set; }="";
    public string Scheme { get; set; }="";
    public bool Widevine { get; set; }
    public bool PlayReady { get; set; }
    public bool FairPlay { get; set; }
    public string Status { get; set; }="Queued";
    public DateTimeOffset CreatedUtc { get; set; }
    public DateTimeOffset UpdatedUtc { get; set; }
    public Guid? LeaseId { get; set; }
    public DateTimeOffset? LeaseUntilUtc { get; set; }
    public DateTimeOffset? NextAttemptUtc { get; set; }
    public int ConsecutiveFailures { get; set; }
    public DateTimeOffset DeadlineUtc { get; set; }
    public int RetryCount { get; set; }
    public string? FailureCode { get; set; }
    public string? CleanupStatus { get; set; }
    public int CleanupAttempts { get; set; }
    public DateTimeOffset? CleanupNextUtc { get; set; }
    public DateTimeOffset? CleanupCompletedUtc { get; set; }
    public long CreatedBy { get; set; }
    public byte[] RowVersion { get; set; }=[];
}
