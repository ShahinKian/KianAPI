#nullable enable
namespace Kian.InternetRadio.DataAccess.Platform;
public sealed class PlaybackPreference
{
    public Guid TenantId {get;set;}
    public long UserId {get;set;}
    public string? AudioCulture {get;set;}
    public string? SubtitleCulture {get;set;}
    public string SubtitleMode {get;set;}="Auto";
    public bool AudioDescription {get;set;}
    public DateTimeOffset UpdatedUtc {get;set;}
    public byte[] RowVersion {get;set;}=[];
}
