#nullable enable
namespace Kian.InternetRadio.DataAccess.Platform;

public sealed class DrmProtectionPolicy
{
    public Guid TenantId { get; set; }
    public bool Required { get; set; }
    public bool Widevine { get; set; }
    public bool PlayReady { get; set; }
    public bool FairPlay { get; set; }
    public Guid Revision { get; set; }=Guid.NewGuid();
    public DateTimeOffset UpdatedUtc { get; set; }
    public long UpdatedBy { get; set; }
    public byte[] RowVersion { get; set; }=[];
}

public sealed class DrmPackage
{
    public Guid Id { get; set; }=Guid.NewGuid();
    public Guid TenantId { get; set; }
    public Guid ContentId { get; set; }
    public Guid AssetId { get; set; }
    public string ProviderCode { get; set; }="";
    public string ProviderPackageRef { get; set; }="";
    public string Scheme { get; set; }="";
    public bool Widevine { get; set; }
    public bool PlayReady { get; set; }
    public bool FairPlay { get; set; }
    public string Status { get; set; }="Pending";
    public string? SourceSha256 { get; set; }
    public string? PackageSha256 { get; set; }
    public int? StructuralVersion { get; set; }
    public string? StructuralPackageSha256 { get; set; }
    public DateTimeOffset? StructuralVerifiedUtc { get; set; }
    public long? StructuralVerifiedBy { get; set; }
    public int? StructuralArtifactCount { get; set; }
    public long? StructuralByteCount { get; set; }
    public DateTimeOffset? VerifiedUtc { get; set; }
    public long? VerifiedBy { get; set; }
    public DateTimeOffset CreatedUtc { get; set; }
    public long CreatedBy { get; set; }
    public byte[] RowVersion { get; set; }=[];
}

public sealed class DrmPolicyAudit
{
    public Guid Id { get; set; }=Guid.NewGuid();
    public Guid TenantId { get; set; }
    public Guid Revision { get; set; }
    public long ActorId { get; set; }
    public bool Required { get; set; }
    public DateTimeOffset CreatedUtc { get; set; }
}
