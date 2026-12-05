namespace Kian.InternetRadio.DataAccess.Platform;
public sealed class TenantLocalization
{
    public Guid TenantId {get;set;}
    public string DefaultCulture {get;set;}="fa-IR";
    public string TimeZoneId {get;set;}="Asia/Tehran";
    public string Currency {get;set;}="IRR";
    public string Calendar {get;set;}="Persian";
    public DateTimeOffset UpdatedUtc {get;set;}
    public byte[] RowVersion {get;set;}=[];
}
public sealed class TenantLocale
{
    public Guid TenantId {get;set;}
    public string Culture {get;set;}="";
}
