namespace Kian.InternetRadio.DataAccess.Platform;

public sealed class MediaVariant
{
    public List<MediaVariantTrack> Tracks { get; set; } = [];
    public bool IsActive { get; set; } = true;
    public DateTimeOffset? RetiredUtc { get; set; }
    public Guid? WatermarkRevision { get; set; }
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid AssetId { get; set; }
    public Guid TenantId { get; set; }
    public string Format { get; set; } = "HLS";
    public string StorageLocationCode { get; set; } = "primary";
    public string ObjectPrefix { get; set; } = "";
    public string ManifestName { get; set; } = "index.m3u8";
    public int? Height { get; set; }
    public long SizeBytes { get; set; }
    public DateTimeOffset CreatedUtc { get; set; }
}
