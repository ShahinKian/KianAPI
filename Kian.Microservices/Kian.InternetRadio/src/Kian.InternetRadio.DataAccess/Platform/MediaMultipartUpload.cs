#nullable enable
namespace Kian.InternetRadio.DataAccess.Platform;

public sealed class MediaMultipartUpload
{
    public Guid TenantId { get; set; }
    public Guid AssetId { get; set; }
    public string UploadId { get; set; } = "";
    public long PartSizeBytes { get; set; }
    public DateTimeOffset ExpiresUtc { get; set; }
    public long CreatedBy { get; set; }
    public string? ServerSourceSha256 { get; set; }
    public int RecoveryAttempts { get; set; }
    public DateTimeOffset? NextRecoveryUtc { get; set; }
    public byte[] RowVersion { get; set; } = [];
}
