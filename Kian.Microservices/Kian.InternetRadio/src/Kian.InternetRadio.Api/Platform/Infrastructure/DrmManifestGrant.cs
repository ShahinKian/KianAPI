#nullable enable
using Kian.InternetRadio.DataAccess.Platform;

namespace Kian.InternetRadio.Api.Platform.Infrastructure;

public sealed record DrmManifestGrant(Guid TenantId,Guid AssetId,Guid SessionId,string System,string PackageSha256,
    string Format,string Url,DateTimeOffset ExpiresUtc);
