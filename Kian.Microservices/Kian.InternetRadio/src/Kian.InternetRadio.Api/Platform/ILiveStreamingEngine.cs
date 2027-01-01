#nullable enable
using System.Security.Cryptography;
using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Api.Platform;

// Contract for an external media engine. A lease is permission to publish, not evidence of media flow.
internal interface ILiveStreamingEngine
{
    Task<Guid?> AdmitAsync(Guid tenant,Guid channel,Guid source,long engine,string key,CancellationToken ct);
    Task<bool> RenewAsync(Guid tenant,Guid channel,Guid lease,long engine,CancellationToken ct);
    Task<bool> EndAsync(Guid tenant,Guid channel,Guid lease,long engine,CancellationToken ct);
}
