namespace Kian.InternetRadio.DataAccess.Platform;

public sealed class ContentRights
{
    public Guid TenantId { get; set; }
    public Guid ContentId { get; set; }
    public string RightsHolder { get; set; } = "";
    public string LicenseReference { get; set; } = "";
    public DateTimeOffset ValidFromUtc { get; set; }
    public DateTimeOffset? ValidUntilUtc { get; set; }
    public bool AllowOnDemand { get; set; }
    public bool AllowLinear { get; set; }
    public bool AllowAdvertising { get; set; }
}
