#nullable enable
using Kian.InternetRadio.DataAccess.Platform;

namespace Kian.InternetRadio.Api.Platform.Infrastructure;

public static class DrmStructuralEvidence
{
    public static bool Required(IConfiguration config)=>config.GetValue<bool>("MediaProtection:Drm:StructuralVerificationRequired") ||
        config.GetValue<bool>("MediaProtection:Drm:StructuralPlaybackRequired");
    public static bool Allows(DrmPackage row,IConfiguration config)=>!config.GetValue<bool>("MediaProtection:Drm:StructuralPlaybackRequired") ||
        (row.StructuralVersion==DrmStructuralVerifier.CurrentVersion && row.StructuralVerifiedUtc.HasValue &&
         row.StructuralVerifiedBy>0 && row.StructuralArtifactCount>0 && row.StructuralByteCount>0 &&
         row.PackageSha256 is {Length:64} && string.Equals(row.PackageSha256,row.StructuralPackageSha256,StringComparison.Ordinal));
    public static void Record(DrmPackage row,string digest,long actor,DrmStructuralVerifier.Evidence evidence)
    {
        row.StructuralVersion=evidence.Version; row.StructuralPackageSha256=digest.ToUpperInvariant();
        row.StructuralVerifiedUtc=DateTimeOffset.UtcNow; row.StructuralVerifiedBy=actor;
        row.StructuralArtifactCount=evidence.ArtifactCount; row.StructuralByteCount=evidence.ByteCount;
    }
}
