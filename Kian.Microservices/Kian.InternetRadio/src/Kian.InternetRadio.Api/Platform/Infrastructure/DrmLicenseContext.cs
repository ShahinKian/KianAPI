#nullable enable
using Kian.InternetRadio.DataAccess.Platform;

namespace Kian.InternetRadio.Api.Platform.Infrastructure;

public sealed record DrmLicenseContext(Guid TenantId,Guid AssetId,Guid SessionId,string System,int LifetimeSeconds);
