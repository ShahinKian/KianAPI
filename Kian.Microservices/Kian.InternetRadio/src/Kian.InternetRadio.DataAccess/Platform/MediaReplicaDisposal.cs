namespace Kian.InternetRadio.DataAccess.Platform;

public sealed class MediaReplicaDisposal
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TenantId { get; set; }
    public Guid AssetId { get; set; }
    public Guid ReplicaId { get; set; }
    public string Kind { get; set; } = "";
    public string LocationCode { get; set; } = "";
    public string ObjectPrefix { get; set; } = "";
    public long SizeBytes { get; set; }
    public string Status { get; set; } = "Held";
    public bool DeletionStarted { get; set; }
    public DateTimeOffset CreatedUtc { get; set; }
    public DateTimeOffset EligibleUtc { get; set; }
    public long CreatedBy { get; set; }
    public DateTimeOffset? ResolvedUtc { get; set; }
    public long? ResolvedBy { get; set; }
    public byte[] RowVersion { get; set; } = [];
}
