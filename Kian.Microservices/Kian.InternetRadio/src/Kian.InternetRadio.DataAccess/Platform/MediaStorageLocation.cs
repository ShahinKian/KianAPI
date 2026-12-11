#nullable enable
namespace Kian.InternetRadio.DataAccess.Platform;

public sealed class MediaStorageLocation
{
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public string? Country { get; set; }
    public bool IsArchive { get; set; }
    public bool Enabled { get; set; }
    public long CapacityBytes { get; set; }
    public byte[] RowVersion { get; set; } = [];
}
