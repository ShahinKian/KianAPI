namespace Kian.InternetRadio.DataAccess.Platform;

public sealed class MediaCaption
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TenantId { get; set; }
    public Guid AssetId { get; set; }
    public string Language { get; set; } = "";
    public string Kind { get; set; } = "Subtitles";
    public string Label { get; set; } = "";
    public string WebVtt { get; set; } = "";
    public long SizeBytes { get; set; }
    public DateTimeOffset CreatedUtc { get; set; }
    public byte[] RowVersion { get; set; } = [];
}
