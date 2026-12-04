#nullable enable
using Kian.InternetRadio.DataAccess.Platform;

namespace Kian.InternetRadio.Api.Platform.Infrastructure;

public sealed record DrmPackageAttestation(Guid TenantId,Guid AssetId,string PackageRef,string Scheme,
    bool Widevine,bool PlayReady,bool FairPlay,bool Encrypted,string SourceSha256,string PackageSha256);

public sealed record DrmLicenseContext(Guid TenantId,Guid AssetId,Guid SessionId,string System,int LifetimeSeconds);

public sealed record DrmManifestGrant(Guid TenantId,Guid AssetId,Guid SessionId,string System,string PackageSha256,
    string Format,string Url,DateTimeOffset ExpiresUtc);

public sealed record DrmPackagingReceipt(Guid TenantId,Guid AssetId,Guid JobId,string SourceSha256,string Scheme,
    bool Widevine,bool PlayReady,bool FairPlay,string Status,string? PackageRef);

public sealed record DrmCleanupReceipt(Guid TenantId,Guid AssetId,Guid JobId,string SourceSha256,string Status);

public interface IDrmLicenseProvider
{
    Task<DrmArtifactInventory> FetchInventoryAsync(DrmPackage package,string packageSha256,CancellationToken ct);
    Task<byte[]> FetchArtifactAsync(DrmPackage package,string packageSha256,string artifactId,string sha256,CancellationToken ct);
    Task<DrmCleanupReceipt> CleanupAsync(DrmPackagingJob job,CancellationToken ct);
    Task<DrmPackagingReceipt> PackageAsync(DrmPackagingJob job,CancellationToken ct);
    Task<DrmPackageAttestation> VerifyAsync(DrmPackage package,string sourceSha256,CancellationToken ct);
    Task<DrmManifestGrant> ManifestAsync(DrmPackage package,DrmLicenseContext context,CancellationToken ct);
    Task<byte[]> IssueAsync(DrmPackage package,DrmLicenseContext context,byte[] challenge,CancellationToken ct);
}

