#nullable enable
namespace Kian.InternetRadio.DataAccess.Platform;

public sealed class MediaRelocation
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TenantId { get; set; }
    public Guid AssetId { get; set; }
    public string SourceCode { get; set; } = "";
    public string DestinationCode { get; set; } = "";
    public string Sha256 { get; set; } = "";
    public long SizeBytes { get; set; }
    public string Status { get; set; } = "PendingVerification";
    public string Purpose { get; set; } = "Move";
    public Guid? RecoveryReplicaId { get; set; }
    public bool AutoCopy { get; set; }
    public int CopyAttempts { get; set; }
    public Guid? CopyLeaseId { get; set; }
    public DateTimeOffset? CopyLeaseUntilUtc { get; set; }
    public DateTimeOffset? DestinationVerifiedUtc { get; set; }
    public string? CopyError { get; set; }
    public DateTimeOffset CreatedUtc { get; set; }
    public DateTimeOffset? CancelledUtc { get; set; }
    public long? CancelledBy { get; set; }
    public DateTimeOffset? PromotedUtc { get; set; }
    public DateTimeOffset? SourceReleasedUtc { get; set; }
    public long CreatedBy { get; set; }
    public byte[] RowVersion { get; set; } = [];
}
