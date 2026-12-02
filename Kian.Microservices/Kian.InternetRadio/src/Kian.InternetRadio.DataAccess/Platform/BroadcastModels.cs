namespace Kian.InternetRadio.DataAccess.Platform;

public sealed class BroadcastPlan
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TenantId { get; set; }
    public Guid ChannelId { get; set; }
    public DateOnly BroadcastDate { get; set; }
    public string TimeZoneId { get; set; } = "";
    public DateTimeOffset StartUtc { get; set; }
    public DateTimeOffset EndUtc { get; set; }
    public int Revision { get; set; }
    public string Status { get; set; } = "Draft";
    public long CreatedBy { get; set; }
    public DateTimeOffset CreatedUtc { get; set; }
    public long? ApprovedBy { get; set; }
    public DateTimeOffset? ApprovedUtc { get; set; }
    public byte[] RowVersion { get; set; } = [];
}

public sealed class BroadcastSlot
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid PlanId { get; set; }
    public string Title { get; set; } = "";
    public string Kind { get; set; } = "";
    public DateTimeOffset StartUtc { get; set; }
    public DateTimeOffset EndUtc { get; set; }
    public Guid? AssetId { get; set; }
    public Guid? SourceId { get; set; }
    public Guid? CreativeId { get; set; }
    public Guid? FallbackAssetId { get; set; }
    public long InPointMilliseconds { get; set; }
    public string TimingMode { get; set; } = "Fixed";
    public bool IsRepeat { get; set; }
    public bool AllowAds { get; set; }
}

public sealed class BroadcastExecution
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid PlanId { get; set; }
    public Guid SlotId { get; set; }
    public Guid EventId { get; set; }
    public string EventType { get; set; } = "";
    public DateTimeOffset RecordedUtc { get; set; }
    public DateTimeOffset ActualUtc { get; set; }
    public string Detail { get; set; } = "";
    public long RecordedBy { get; set; }
}
