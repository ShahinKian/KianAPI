#nullable enable
namespace Kian.InternetRadio.DataAccess.Platform;

public sealed class MediaAsset
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TenantId { get; set; }
    public Guid ContentId { get; set; }
    public string Name { get; set; } = "";
    public string ContentType { get; set; } = "";
    public long SizeBytes { get; set; }
    public string Status { get; set; } = "Pending";
    public long? DurationMilliseconds { get; set; }
    public int? Width { get; set; }
    public int? Height { get; set; }
    public string? Sha256 { get; set; }
    public bool ReprocessRequested { get; set; }
    public int? RequestedMaxHeight { get; set; }
    public long ReservedDerivativeBytes { get; set; }
    public int ProcessingAttempts { get; set; }
    public Guid? ProcessingLeaseId { get; set; }
    public DateTimeOffset? ProcessingLeaseUntilUtc { get; set; }
    public string? ProcessingError { get; set; }
    public string StorageLocationCode { get; set; } = "primary";
    public string StorageKey { get; set; } = "";
    public DateTimeOffset CreatedUtc { get; set; }
    public byte[] RowVersion { get; set; } = [];
}

public sealed class MediaOutbox
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TenantId { get; set; }
    public string Type { get; set; } = "";
    public string Payload { get; set; } = "";
    public DateTimeOffset CreatedUtc { get; set; }
    public DateTimeOffset? PublishedUtc { get; set; }
    public int Attempts { get; set; }
    public DateTimeOffset NextAttemptUtc { get; set; }
    public Guid? LeaseId { get; set; }
    public DateTimeOffset? LeaseUntilUtc { get; set; }
}
