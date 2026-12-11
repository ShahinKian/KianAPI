#nullable enable
namespace Kian.InternetRadio.DataAccess.Platform;

public sealed class MediaVariantReplica
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TenantId { get; set; }
    public Guid AssetId { get; set; }
    public Guid VariantId { get; set; }
    public string SourceCode { get; set; } = "";
    public string DestinationCode { get; set; } = "";
    public string Purpose { get; set; } = "Replica";
    public Guid? ArchiveSourceReplicaId { get; set; }
    public long SizeBytes { get; set; }
    public string Status { get; set; } = "Queued";
    public int Attempts { get; set; }
    public Guid? LeaseId { get; set; }
    public DateTimeOffset? LeaseUntilUtc { get; set; }
    public DateTimeOffset CreatedUtc { get; set; }
    public DateTimeOffset? VerifiedUtc { get; set; }
    public int ObjectCount { get; set; }
    public string? Error { get; set; }
    public byte[] RowVersion { get; set; } = [];
}
