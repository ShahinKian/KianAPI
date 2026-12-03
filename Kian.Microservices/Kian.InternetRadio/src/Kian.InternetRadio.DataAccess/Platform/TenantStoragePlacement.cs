namespace Kian.InternetRadio.DataAccess.Platform;

public sealed class TenantStoragePlacement
{
    public Guid TenantId { get; set; }
    public string LocationCode { get; set; } = "primary";
    public byte[] RowVersion { get; set; } = [];
}
