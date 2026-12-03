namespace Kian.InternetRadio.DataAccess.Platform;

public sealed class MediaQuarantine
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TenantId { get; set; }
    public Guid AssetId { get; set; }
    public string StorageLocationCode { get; set; } = "primary";
    public string ObjectKey { get; set; } = "";
    public string ETag { get; set; } = "";
    public long SizeBytes { get; set; }
    public string Status { get; set; } = "Held";
    public DateTimeOffset CreatedUtc { get; set; }
    public DateTimeOffset EligibleUtc { get; set; }
    public long CreatedBy { get; set; }
    public DateTimeOffset? ResolvedUtc { get; set; }
    public long? ResolvedBy { get; set; }
    public byte[] RowVersion { get; set; } = [];
}
