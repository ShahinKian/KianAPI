namespace Kian.InternetRadio.DataAccess.Platform;

public sealed class HlsKeyVersion
{
    public string Version { get; set; } = "";
    public string Status { get; set; } = "Staged";
    public DateTimeOffset CreatedUtc { get; set; }
    public long CreatedBy { get; set; }
    public DateTimeOffset? ScheduledActivationUtc { get; set; }
    public long? ScheduledBy { get; set; }
    public DateTimeOffset? ActivatedUtc { get; set; }
    public DateTimeOffset? RetiredUtc { get; set; }
    public DateTimeOffset? RevokedUtc { get; set; }
    public byte[] RowVersion { get; set; } = [];
}

public sealed class HlsKeyLifecycleAudit
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Version { get; set; } = "";
    public string Action { get; set; } = "";
    public long ActorId { get; set; }
    public DateTimeOffset CreatedUtc { get; set; }
}
