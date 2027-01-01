using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Api.Platform.Infrastructure;

public sealed class MediaProcessingLease(IServiceScopeFactory scopes)
{
    public const int MaxAttempts = 3;
    // Renewable short lease; final writes are fenced by lease identity and rowversion.
    public static readonly TimeSpan JobLimit = TimeSpan.FromHours(6);
    private static readonly TimeSpan LeaseLimit = TimeSpan.FromMinutes(5);

    public async Task<Guid?> AcquireAsync(Guid tenant,Guid asset,CancellationToken ct)
    {
        await using var scope=scopes.CreateAsyncScope();
        var db=scope.ServiceProvider.GetRequiredService<MediaAssetDbContext>();
        var now=DateTimeOffset.UtcNow;
        var id=Guid.NewGuid();
        var count=await db.Assets.Where(x=>x.TenantId==tenant && x.Id==asset && (x.Status=="Uploaded" || (x.Status=="Ready" && x.ReprocessRequested)) &&
            x.ProcessingAttempts<MaxAttempts && (x.ProcessingLeaseUntilUtc==null || x.ProcessingLeaseUntilUtc<=now))
            .ExecuteUpdateAsync(s=>s.SetProperty(x=>x.ProcessingLeaseId,(Guid?)id)
                .SetProperty(x=>x.ProcessingLeaseUntilUtc,(DateTimeOffset?)now.Add(LeaseLimit))
                .SetProperty(x=>x.ProcessingAttempts,x=>x.ProcessingAttempts+1),ct);
        return count==1?id:null;
    }

    public async Task<bool> RenewAsync(Guid tenant,Guid asset,Guid lease,CancellationToken ct)
    {
        await using var scope=scopes.CreateAsyncScope();
        var db=scope.ServiceProvider.GetRequiredService<MediaAssetDbContext>();
        var now=DateTimeOffset.UtcNow;
        return await db.Assets.Where(x=>x.TenantId==tenant && x.Id==asset && (x.Status=="Uploaded" || (x.Status=="Ready" && x.ReprocessRequested)) &&
            x.ProcessingLeaseId==lease && x.ProcessingLeaseUntilUtc>now)
            .ExecuteUpdateAsync(s=>s.SetProperty(x=>x.ProcessingLeaseUntilUtc,(DateTimeOffset?)now.Add(LeaseLimit)),ct)==1;
    }

    public async Task<bool> IsPendingAsync(Guid tenant,Guid asset,CancellationToken ct)
    {
        await using var scope=scopes.CreateAsyncScope();
        var db=scope.ServiceProvider.GetRequiredService<MediaAssetDbContext>();
        var now=DateTimeOffset.UtcNow;
        await db.Assets.Where(x=>x.TenantId==tenant && x.Id==asset && (x.Status=="Uploaded" || (x.Status=="Ready" && x.ReprocessRequested)) &&
            x.ProcessingAttempts>=MaxAttempts && (x.ProcessingLeaseUntilUtc==null || x.ProcessingLeaseUntilUtc<=now))
            .ExecuteUpdateAsync(s=>s.SetProperty(x=>x.Status,x=>x.ReprocessRequested?"Ready":"Failed").SetProperty(x=>x.ReprocessRequested,false).SetProperty(x=>x.RequestedMaxHeight,(int?)null).SetProperty(x=>x.ProcessingError,"AttemptsExhausted")
                .SetProperty(x=>x.ProcessingLeaseId,(Guid?)null).SetProperty(x=>x.ProcessingLeaseUntilUtc,(DateTimeOffset?)null),ct);
        return await db.Assets.AnyAsync(x=>x.TenantId==tenant && x.Id==asset && (x.Status=="Uploaded" || (x.Status=="Ready" && x.ReprocessRequested)),ct);
    }

    public async Task FailAsync(Guid tenant,Guid asset,Guid lease,string error,CancellationToken ct)
    {
        await using var scope=scopes.CreateAsyncScope();
        var db=scope.ServiceProvider.GetRequiredService<MediaAssetDbContext>();
        await db.Assets.Where(x=>x.TenantId==tenant && x.Id==asset && (x.Status=="Uploaded" || (x.Status=="Ready" && x.ReprocessRequested)) && x.ProcessingLeaseId==lease)
            // Keep one atomic SQL CASE expression; extracting a helper cannot be translated by EF Core.
#pragma warning disable S3358
            .ExecuteUpdateAsync(s=>s.SetProperty(x=>x.Status,x=>x.ReprocessRequested?"Ready":x.ProcessingAttempts>=MaxAttempts?"Failed":"Uploaded")
#pragma warning restore S3358
                .SetProperty(x=>x.ReprocessRequested,x=>x.ReprocessRequested && x.ProcessingAttempts<MaxAttempts).SetProperty(x=>x.RequestedMaxHeight,x=>x.ProcessingAttempts>=MaxAttempts?(int?)null:x.RequestedMaxHeight).SetProperty(x=>x.ProcessingError,error).SetProperty(x=>x.ProcessingLeaseId,(Guid?)null)
                .SetProperty(x=>x.ProcessingLeaseUntilUtc,(DateTimeOffset?)null),ct);
    }
}
