namespace Kian.InternetRadio.DataAccess.Platform;
public sealed class UserLocalePreference
{
    public Guid TenantId {get;set;}
    public long UserId {get;set;}
    public string Culture {get;set;}="";
    public DateTimeOffset UpdatedUtc {get;set;}
    public byte[] RowVersion {get;set;}=[];
}
