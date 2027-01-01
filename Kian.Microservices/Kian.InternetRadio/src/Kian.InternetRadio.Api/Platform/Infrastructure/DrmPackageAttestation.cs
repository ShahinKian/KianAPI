#nullable enable
using Kian.InternetRadio.DataAccess.Platform;

namespace Kian.InternetRadio.Api.Platform.Infrastructure;

public sealed record DrmPackageAttestation(Guid TenantId,Guid AssetId,string PackageRef,string Scheme,
    bool Widevine,bool PlayReady,bool FairPlay,bool Encrypted,string SourceSha256,string PackageSha256);
