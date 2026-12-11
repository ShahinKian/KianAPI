#nullable enable
namespace Kian.InternetRadio.DataAccess.Platform;

public sealed class MediaReplica
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TenantId { get; set; }
    public Guid AssetId { get; set; }
    public string SourceCode { get; set; } = "";
    public string DestinationCode { get; set; } = "";
    public string Sha256 { get; set; } = "";
    public Guid? ColdRestoreId { get; set; }
    public long SizeBytes { get; set; }
    public string Status { get; set; } = "Queued";
    public string? MultipartUploadId { get; set; }
    public int CompletedParts { get; set; }
    public int Attempts { get; set; }
    public Guid? LeaseId { get; set; }
    public DateTimeOffset? LeaseUntilUtc { get; set; }
    public DateTimeOffset CreatedUtc { get; set; }
    public DateTimeOffset? VerifiedUtc { get; set; }
    public long CreatedBy { get; set; }
    public string? Error { get; set; }
    public byte[] RowVersion { get; set; } = [];
}
