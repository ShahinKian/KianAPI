#nullable enable
using Kian.InternetRadio.DataAccess.Platform;

namespace Kian.InternetRadio.Api.Platform.Infrastructure;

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
