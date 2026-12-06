#nullable enable
namespace Kian.InternetRadio.DataAccess.Platform;
public sealed class AudiencePackage
{
    public Guid TenantId {get;set;}
    public Guid Id {get;set;}
    public string Name {get;set;}="";
    public bool Enabled {get;set;}
    public DateTimeOffset UpdatedUtc {get;set;}
    public long ActorId {get;set;}
    public byte[] RowVersion {get;set;}=[];
}
public sealed class AudiencePackageContent
{
    public Guid TenantId {get;set;}
    public Guid PackageId {get;set;}
    public Guid ContentId {get;set;}
}
public sealed class AudiencePackageMembership
{
    public Guid TenantId {get;set;}
    public Guid PackageId {get;set;}
    public long UserId {get;set;}
    public DateTimeOffset StartsUtc {get;set;}
    public DateTimeOffset EndsUtc {get;set;}
    public bool Revoked {get;set;}
    public long ActorId {get;set;}
    public byte[] RowVersion {get;set;}=[];
}

public sealed class AudiencePackageAudit
{
    public Guid Id {get;set;}=Guid.NewGuid();
    public Guid TenantId {get;set;}
    public Guid PackageId {get;set;}
    public long ActorId {get;set;}
    public long? UserId {get;set;}
    public string Action {get;set;}="";
    public string? BeforeJson {get;set;}
    public string AfterJson {get;set;}="";
    public DateTimeOffset CreatedUtc {get;set;}
}
