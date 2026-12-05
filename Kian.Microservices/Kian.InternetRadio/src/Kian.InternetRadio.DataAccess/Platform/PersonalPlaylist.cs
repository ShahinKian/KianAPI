namespace Kian.InternetRadio.DataAccess.Platform;
public sealed class PersonalPlaylist
{
    public Guid TenantId {get;set;}
    public Guid CenterId {get;set;}
    public long UserId {get;set;}
    public Guid Id {get;set;}=Guid.NewGuid();
    public string Title {get;set;}="";
    public DateTimeOffset UpdatedUtc {get;set;}
    public byte[] RowVersion {get;set;}=[];
}
public sealed class PersonalPlaylistItem
{
    public Guid TenantId {get;set;}
    public Guid CenterId {get;set;}
    public long UserId {get;set;}
    public Guid PlaylistId {get;set;}
    public int Position {get;set;}
    public Guid ContentId {get;set;}
}
