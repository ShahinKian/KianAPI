#nullable enable
using Kian.InternetRadio.DataAccess.Platform;

namespace Kian.InternetRadio.Api.Platform.Infrastructure;

public sealed record DrmCleanupReceipt(Guid TenantId,Guid AssetId,Guid JobId,string SourceSha256,string Status);
