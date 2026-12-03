namespace Kian.InternetRadio.DataAccess.Platform;

public sealed class MediaRetentionPolicy
{
    public Guid TenantId { get; set; }
    public int RetiredVariantDays { get; set; } = 30;
    public int ArchiveCandidateDays { get; set; } = 365;
    public byte[] RowVersion { get; set; } = [];
}
