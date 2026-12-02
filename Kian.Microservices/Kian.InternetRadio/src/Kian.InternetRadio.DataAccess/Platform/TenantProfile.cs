namespace Kian.InternetRadio.DataAccess.Platform;

public sealed class TenantProfile
{
    public Guid TenantId { get; set; }
    public string CustomerType { get; set; } = "";
    public string LegalName { get; set; } = "";
    public string RegistrationNumber { get; set; } = "";
    public string ContactEmail { get; set; } = "";
    public string ContactPhone { get; set; } = "";
    public string BillingAddress { get; set; } = "";
    public string TimeZoneId { get; set; } = "Asia/Tehran";
    public string Locale { get; set; } = "fa-IR";
    public DateTimeOffset UpdatedUtc { get; set; }
    public long UpdatedBy { get; set; }
    public byte[] RowVersion { get; set; } = [];
}
