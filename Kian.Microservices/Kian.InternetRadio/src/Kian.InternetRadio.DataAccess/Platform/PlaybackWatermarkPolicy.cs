namespace Kian.InternetRadio.DataAccess.Platform;

public sealed class PlaybackWatermarkPolicy
{
    public Guid TenantId { get; set; }
    public bool Enabled { get; set; }
    public int OpacityPercent { get; set; } = 35;
    public int MoveIntervalSeconds { get; set; } = 20;
    public Guid Revision { get; set; } = Guid.NewGuid();
    public byte[] RowVersion { get; set; } = [];
}

public sealed class PlaybackWatermarkAudit
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TenantId { get; set; }
    public Guid SessionId { get; set; }
    public long ActorId { get; set; }
    public DateTimeOffset CreatedUtc { get; set; }
}
