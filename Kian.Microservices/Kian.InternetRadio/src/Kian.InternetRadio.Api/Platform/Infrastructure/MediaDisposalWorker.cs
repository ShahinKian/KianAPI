using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Api.Platform.Infrastructure;

// Continues only explicitly started deletion journals. Never creates holds,
// initiates a first destructive operation, or releases capacity automatically.
public sealed class MediaDisposalWorker(IServiceScopeFactory scopes,MediaStorageRouter router,IConfiguration config,
    ILogger<MediaDisposalWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer=new PeriodicTimer(TimeSpan.FromMinutes(1));
        do
        {
            if(config.GetValue<bool>("MediaMaintenance:DisposalWorkerEnabled"))
            {
                try { await SweepAsync(stoppingToken); }
                catch(OperationCanceledException) when(stoppingToken.IsCancellationRequested) { break; }
                catch(Exception ex) { logger.LogWarning("Disposal sweep failed: {ErrorType}",ex.GetType().Name); }
            }
        } while(await timer.WaitForNextTickAsync(stoppingToken));
    }
    private async Task SweepAsync(CancellationToken ct)
    {
        if(!config.GetValue<bool>("MediaMaintenance:ReconciliationEnabled")) return;
        // Bound each sweep. Separate scopes prevent stale tracked rows between jobs.
        await using var scope=scopes.CreateAsyncScope();
        var db=scope.ServiceProvider.GetRequiredService<MediaAssetDbContext>();
        var now=DateTimeOffset.UtcNow;
        if(config.GetValue<bool>("MediaMaintenance:RetiredVariantDeletionEnabled"))
        {
            var jobs=await db.VariantDisposals.AsNoTracking().Where(x=>x.Status=="Held" && x.DeletionStarted && x.EligibleUtc<=now)
                .OrderBy(x=>x.Id).Select(x=>new {x.Id,x.TenantId,x.RowVersion}).Take(20).ToListAsync(ct);
            foreach(var job in jobs)
                await RunAsync(job.TenantId,job.Id,job.RowVersion,false,ct);
        }
        if(config.GetValue<bool>("MediaMaintenance:ReplicaDeletionEnabled"))
        {
            var jobs=await db.ReplicaDisposals.AsNoTracking().Where(x=>x.Status=="Held" && x.DeletionStarted && x.EligibleUtc<=now)
                .OrderBy(x=>x.Id).Select(x=>new {x.Id,x.TenantId,x.RowVersion}).Take(20).ToListAsync(ct);
            foreach(var job in jobs)
                await RunAsync(job.TenantId,job.Id,job.RowVersion,true,ct);
        }
    }
    private async Task RunAsync(Guid tenant,Guid id,byte[] version,bool replica,CancellationToken ct)
    {
        try
        {
            await using var scope=scopes.CreateAsyncScope();
            var db=scope.ServiceProvider.GetRequiredService<MediaAssetDbContext>();
            var library=scope.ServiceProvider.GetRequiredService<LibraryDbContext>();
            using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromMinutes(15));
            var result=replica
                ? await MediaReplicaDisposalEndpoints.DeleteBatchAsync(tenant,id,new(version),db,library,router,config,true,timeout.Token)
                : await MediaVariantDisposalEndpoints.DeleteBatchAsync(tenant,id,new(version),db,library,router,config,true,timeout.Token);
            logger.LogInformation("Disposal batch {DisposalId}: {Status}",id,(result as IStatusCodeHttpResult)?.StatusCode);
        }
        catch(Exception ex) when(!ct.IsCancellationRequested)
        { logger.LogWarning("Disposal batch {DisposalId} failed: {ErrorType}",id,ex.GetType().Name); }
    }
}
