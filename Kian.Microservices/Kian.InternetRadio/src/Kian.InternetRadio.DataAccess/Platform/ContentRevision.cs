namespace Kian.InternetRadio.DataAccess.Platform;

public sealed class ContentRevision
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TenantId { get; set; }
    public Guid ContentId { get; set; }
    public long ActorId { get; set; }
    public string Action { get; set; } = "";
    public string SnapshotJson { get; set; } = "";
    public string Note { get; set; } = "";
    public DateTimeOffset CreatedUtc { get; set; }
}
