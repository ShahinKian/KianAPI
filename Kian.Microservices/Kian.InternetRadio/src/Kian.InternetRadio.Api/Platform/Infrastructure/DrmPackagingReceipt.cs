#nullable enable
using Kian.InternetRadio.DataAccess.Platform;

namespace Kian.InternetRadio.Api.Platform.Infrastructure;

public sealed record DrmPackagingReceipt(Guid TenantId,Guid AssetId,Guid JobId,string SourceSha256,string Scheme,
    bool Widevine,bool PlayReady,bool FairPlay,string Status,string? PackageRef);
