#nullable enable
namespace Kian.InternetRadio.DataAccess.Platform;

public sealed class MediaColdRestore
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TenantId { get; set; }
    public Guid AssetId { get; set; }
    public Guid ReplicaId { get; set; }
    public string LocationCode { get; set; } = "";
    public string ObjectKey { get; set; } = "";
    public string Sha256 { get; set; } = "";
    public long SizeBytes { get; set; }
    public string Status { get; set; } = "Queued";
    public int Days { get; set; } = 3;
    public string Tier { get; set; } = "Standard";
    public int Attempts { get; set; }
    public Guid? LeaseId { get; set; }
    public DateTimeOffset? LeaseUntilUtc { get; set; }
    public DateTimeOffset NextCheckUtc { get; set; }
    public DateTimeOffset CreatedUtc { get; set; }
    public DateTimeOffset? AvailableUntilUtc { get; set; }
    public DateTimeOffset? VerifiedUtc { get; set; }
    public long CreatedBy { get; set; }
    public string? Error { get; set; }
    public byte[] RowVersion { get; set; } = [];
}
