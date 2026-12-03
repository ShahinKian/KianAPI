namespace Kian.InternetRadio.DataAccess.Platform;

public sealed class MediaColdTransition
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TenantId { get; set; }
    public Guid AssetId { get; set; }
    public Guid ReplicaId { get; set; }
    public string Kind { get; set; } = "";
    public string LocationCode { get; set; } = "";
    public string StorageClass { get; set; } = "";
    public string Status { get; set; } = "Queued";
    public int TaggedObjects { get; set; }
    public int ObjectCount { get; set; }
    public int Attempts { get; set; }
    public Guid? LeaseId { get; set; }
    public DateTimeOffset? LeaseUntilUtc { get; set; }
    public DateTimeOffset CreatedUtc { get; set; }
    public DateTimeOffset? TaggedUtc { get; set; }
    public long CreatedBy { get; set; }
    public string? Error { get; set; }
    public byte[] RowVersion { get; set; } = [];
}
