namespace Kian.InternetRadio.DataAccess.Platform;

public sealed class LibraryContentTranslation
{
    public Guid TenantId {get;set;}
    public Guid ContentId {get;set;}
    public string Culture {get;set;}="";
    public string Title {get;set;}="";
    public string Description {get;set;}="";
    public string SeoTitle {get;set;}="";
    public string SeoDescription {get;set;}="";
    public DateTimeOffset UpdatedUtc {get;set;}
    public byte[] RowVersion {get;set;}=[];
}

public sealed class ContentCategoryTranslation
{
    public Guid TenantId {get;set;}
    public Guid CategoryId {get;set;}
    public string Culture {get;set;}="";
    public string Name {get;set;}="";
    public DateTimeOffset UpdatedUtc {get;set;}
    public byte[] RowVersion {get;set;}=[];
}

public sealed class ContentPersonTranslation
{
    public Guid TenantId {get;set;}
    public Guid PersonId {get;set;}
    public string Culture {get;set;}="";
    public string Name {get;set;}="";
    public string Biography {get;set;}="";
    public DateTimeOffset UpdatedUtc {get;set;}
    public byte[] RowVersion {get;set;}=[];
}
