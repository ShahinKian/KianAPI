namespace Kian.InternetRadio.DataAccess.Platform;

public sealed class MediaWatermarkPolicy
{
    public Guid TenantId { get; set; }
    public bool Enabled { get; set; }
    public string Text { get; set; } = "";
    public Guid? LogoAssetId { get; set; }
    public int LogoWidthPercent { get; set; } = 15;
    public string Position { get; set; } = "BottomRight";
    public int OpacityPercent { get; set; } = 65;
    public Guid Revision { get; set; } = Guid.NewGuid();
    public byte[] RowVersion { get; set; } = [];
}
