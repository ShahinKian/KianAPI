namespace Kian.InternetRadio.DataAccess.Platform;

public sealed class PlaybackSession
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TenantId { get; set; }
    public Guid CenterId { get; set; }
    public Guid ContentId { get; set; }
    public Guid? AssetId { get; set; }
    public long UserId { get; set; }
    public string MediaKind { get; set; } = "";
    public int DurationSeconds { get; set; }
    public int PositionSeconds { get; set; }
    public DateTimeOffset StartedUtc { get; set; }
    public DateTimeOffset LastSeenUtc { get; set; }
    public DateTimeOffset ExpiresUtc { get; set; }
    public DateTimeOffset? EndedUtc { get; set; }
    public byte[] RowVersion { get; set; } = [];
}
