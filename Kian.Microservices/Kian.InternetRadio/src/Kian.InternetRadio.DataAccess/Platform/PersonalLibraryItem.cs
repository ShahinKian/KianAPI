namespace Kian.InternetRadio.DataAccess.Platform;

public sealed class PersonalLibraryItem
{
    public Guid TenantId {get;set;}
    public Guid CenterId {get;set;}
    public long UserId {get;set;}
    public string Kind {get;set;} = "";
    public Guid ContentId {get;set;}
    public DateTimeOffset CreatedUtc {get;set;}
}
