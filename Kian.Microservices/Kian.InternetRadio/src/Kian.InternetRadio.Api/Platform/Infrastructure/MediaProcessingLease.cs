using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Api.Platform.Infrastructure;

public sealed class MediaProcessingLease(IServiceScopeFactory scopes)
{
    public const int MaxAttempts = 3;
    // The full job is capped at six hours; lease includes time for cleanup and persistence.
    public static readonly TimeSpan JobLimit = TimeSpan.FromHours(6);
    private static readonly TimeSpan LeaseLimit = TimeSpan.FromHours(7);

    public async Task<Guid?> AcquireAsync(Guid tenant,Guid asset,CancellationToken ct)
    {
        await using var scope=scopes.CreateAsyncScope();
        var db=scope.ServiceProvider.GetRequiredService<MediaAssetDbContext>();
        var now=DateTimeOffset.UtcNow;
        var id=Guid.NewGuid();
        var count=await db.Assets.Where(x=>x.TenantId==tenant && x.Id==asset && x.Status=="Uploaded" &&
            x.ProcessingAttempts<MaxAttempts && (x.ProcessingLeaseUntilUtc==null || x.ProcessingLeaseUntilUtc<=now))
            .ExecuteUpdateAsync(s=>s.SetProperty(x=>x.ProcessingLeaseId,(Guid?)id)
                .SetProperty(x=>x.ProcessingLeaseUntilUtc,(DateTimeOffset?)now.Add(LeaseLimit))
                .SetProperty(x=>x.ProcessingAttempts,x=>x.ProcessingAttempts+1),ct);
        return count==1?id:null;
    }

    public async Task<bool> IsPendingAsync(Guid tenant,Guid asset,CancellationToken ct)
    {
        await using var scope=scopes.CreateAsyncScope();
        var db=scope.ServiceProvider.GetRequiredService<MediaAssetDbContext>();
        var now=DateTimeOffset.UtcNow;
        await db.Assets.Where(x=>x.TenantId==tenant && x.Id==asset && x.Status=="Uploaded" &&
            x.ProcessingAttempts>=MaxAttempts && (x.ProcessingLeaseUntilUtc==null || x.ProcessingLeaseUntilUtc<=now))
            .ExecuteUpdateAsync(s=>s.SetProperty(x=>x.Status,"Failed").SetProperty(x=>x.ProcessingError,"AttemptsExhausted")
                .SetProperty(x=>x.ProcessingLeaseId,(Guid?)null).SetProperty(x=>x.ProcessingLeaseUntilUtc,(DateTimeOffset?)null),ct);
        return await db.Assets.AnyAsync(x=>x.TenantId==tenant && x.Id==asset && x.Status=="Uploaded",ct);
    }

    public async Task FailAsync(Guid tenant,Guid asset,Guid lease,string error,CancellationToken ct)
    {
        await using var scope=scopes.CreateAsyncScope();
        var db=scope.ServiceProvider.GetRequiredService<MediaAssetDbContext>();
        await db.Assets.Where(x=>x.TenantId==tenant && x.Id==asset && x.Status=="Uploaded" && x.ProcessingLeaseId==lease)
            .ExecuteUpdateAsync(s=>s.SetProperty(x=>x.Status,x=>x.ProcessingAttempts>=MaxAttempts?"Failed":"Uploaded")
                .SetProperty(x=>x.ProcessingError,error).SetProperty(x=>x.ProcessingLeaseId,(Guid?)null)
                .SetProperty(x=>x.ProcessingLeaseUntilUtc,(DateTimeOffset?)null),ct);
    }
}
