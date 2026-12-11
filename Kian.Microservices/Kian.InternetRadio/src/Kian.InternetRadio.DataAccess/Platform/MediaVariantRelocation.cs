#nullable enable
namespace Kian.InternetRadio.DataAccess.Platform;

public sealed class MediaVariantRelocation
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TenantId { get; set; }
    public Guid AssetId { get; set; }
    public Guid VariantId { get; set; }
    public Guid ReplicaId { get; set; }
    public string SourceCode { get; set; } = "";
    public string DestinationCode { get; set; } = "";
    public string ObjectPrefix { get; set; } = "";
    public long SizeBytes { get; set; }
    public string Status { get; set; } = "Pending";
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
    public DateTimeOffset? ReleasedUtc { get; set; }
    public long CreatedBy { get; set; }
    public byte[] RowVersion { get; set; } = [];
}
