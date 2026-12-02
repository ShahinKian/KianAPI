namespace Kian.InternetRadio.DataAccess.Platform;

public sealed class MediaCover
{
    public Guid TenantId { get; set; }
    public Guid ContentId { get; set; }
    public Guid AssetId { get; set; }
    public byte[] RowVersion { get; set; } = [];
}
