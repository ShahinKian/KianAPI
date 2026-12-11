#nullable enable
namespace Kian.InternetRadio.DataAccess.Platform;

public sealed class PlaybackSession
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TenantId { get; set; }
    public Guid CenterId { get; set; }
    public Guid ContentId { get; set; }
    public Guid? LearningCourseId { get; set; }
    public Guid? LearningLessonId { get; set; }
    public Guid? AssetId { get; set; }
    public long UserId { get; set; }
    public string MediaKind { get; set; } = "";
    public int DurationSeconds { get; set; }
    public int PositionSeconds { get; set; }
    public long CreditedPlaybackSeconds { get; set; }
    public DateTimeOffset? PositionUpdatedUtc { get; set; }
    public DateTimeOffset StartedUtc { get; set; }
    public DateTimeOffset LastSeenUtc { get; set; }
    public DateTimeOffset ExpiresUtc { get; set; }
    public DateTimeOffset? EndedUtc { get; set; }
    public Guid? DrmPackageId { get; set; }
    public Guid? DrmPolicyRevision { get; set; }
    public string? DrmSystem { get; set; }
    public string? HlsKeyVersion { get; set; }
    public string? RegionalCountry { get; set; }
    public Guid? HlsVariantId { get; set; }
    public bool EmbeddedWatermarkRequired { get; set; }
    public string? WatermarkCode { get; set; }
    public Guid? WatermarkPolicyRevision { get; set; }
    public int? WatermarkOpacityPercent { get; set; }
    public int? WatermarkMoveIntervalSeconds { get; set; }
    public byte[] RowVersion { get; set; } = [];
}
