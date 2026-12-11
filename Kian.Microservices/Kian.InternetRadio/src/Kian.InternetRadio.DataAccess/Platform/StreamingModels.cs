#nullable enable
namespace Kian.InternetRadio.DataAccess.Platform;

public sealed class LiveChannel
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TenantId { get; set; }
    public Guid CenterId { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string MediaKind { get; set; } = string.Empty;
    public string TimeZoneId { get; set; } = string.Empty;
    public string PosterKey { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
    public bool Enabled { get; set; }
    public bool ClassroomOnly { get; set; }
    public bool AllowAds { get; set; }
    public int DvrSeconds { get; set; }
    public bool RecordingEnabled { get; set; }
    public bool CatchupEnabled { get; set; }
    public int? MaxConcurrentViewers { get; set; }
    public byte[] RowVersion { get; set; } = [];
}

public sealed class LiveSource
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ChannelId { get; set; }
    public string Protocol { get; set; } = string.Empty;
    public string EndpointRef { get; set; } = string.Empty;
    public string SecretRef { get; set; } = string.Empty;
    public int Priority { get; set; }
    public bool Enabled { get; set; }
    public byte[] RowVersion { get; set; } = [];
}

public sealed class LiveOutput
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ChannelId { get; set; }
    public string Protocol { get; set; } = string.Empty;
    public string PlaybackKey { get; set; } = string.Empty;
    public int? Width { get; set; }
    public int? Height { get; set; }
    public int? BitrateKbps { get; set; }
    public bool Enabled { get; set; }
    public byte[] RowVersion { get; set; } = [];
}

public sealed class LiveSchedule
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ChannelId { get; set; }
    public string Title { get; set; } = string.Empty;
    public DateTimeOffset StartUtc { get; set; }
    public DateTimeOffset EndUtc { get; set; }
    public Guid? ContentId { get; set; }
    public bool AllowAds { get; set; }
}

public sealed class LiveHealth
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ChannelId { get; set; }
    public Guid SourceId { get; set; }
    public DateTimeOffset CheckedUtc { get; set; }
    public bool Healthy { get; set; }
    public int? BitrateKbps { get; set; }
    public int? LatencyMilliseconds { get; set; }
    public long? DroppedFrames { get; set; }
}

public sealed class LiveRecording
{
    public bool ReplayApproved {get;set;}
    public DateTimeOffset? ReplayUntilUtc {get;set;}
    public DateTimeOffset? ReplayReviewedUtc {get;set;}
    public long? ReplayReviewedBy {get;set;}
    public int ReplayRevision {get;set;}
    public string? ReplayNote {get;set;}
    public Guid? TenantId {get;set;}
    public Guid? PublisherLeaseId {get;set;}
    public Guid? GenerationId {get;set;}
    public DateTimeOffset? RetainUntilUtc {get;set;}
    public long SizeBytes {get;set;}
    public Guid? ExportContentId {get;set;}
    public DateTimeOffset? CleanupRetryUtc {get;set;}
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ChannelId { get; set; }
    public DateTimeOffset StartedUtc { get; set; }
    public DateTimeOffset? EndedUtc { get; set; }
    public Guid? MediaAssetId { get; set; }
    public string Status { get; set; } = string.Empty;
    public string StorageKey { get; set; } = string.Empty;
}

public sealed class LiveAdBreak
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ChannelId { get; set; }
    public DateTimeOffset StartUtc { get; set; }
    public int DurationSeconds { get; set; }
    public string CueId { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
}

public sealed class LiveIngestCredential
{
    public Guid Id {get;set;}=Guid.NewGuid();
    public Guid TenantId {get;set;}
    public Guid ChannelId {get;set;}
    public Guid SourceId {get;set;}
    public byte[] Digest {get;set;}=[];
    public DateTimeOffset CreatedUtc {get;set;}
    public DateTimeOffset ExpiresUtc {get;set;}
    public DateTimeOffset? RevokedUtc {get;set;}
    public long ActorId {get;set;}
    public byte[] RowVersion {get;set;}=[];
}
