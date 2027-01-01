using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Api.Platform.Infrastructure;

public sealed class DrmPackagingWorker(IServiceScopeFactory scopes,IConfiguration config,ILogger<DrmPackagingWorker> logger):BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer=new PeriodicTimer(TimeSpan.FromSeconds(10));
        do
        {
            if(!config.GetValue<bool>("MediaProtection:Drm:PackagingWorkerEnabled")) continue;
            try
            {
                await using var scope=scopes.CreateAsyncScope();
                var db=scope.ServiceProvider.GetRequiredService<LibraryDbContext>();
                var now=DateTimeOffset.UtcNow;
                var jobs=await db.DrmPackagingJobs.AsNoTracking().Where(x=>(x.Status=="Queued" || x.Status=="Processing") &&
                    (x.NextAttemptUtc==null || x.NextAttemptUtc<=now) && (x.LeaseUntilUtc==null || x.LeaseUntilUtc<=now))
                    .OrderBy(x=>x.NextAttemptUtc ?? x.CreatedUtc).ThenBy(x=>x.Id)
                    .Select(x=>new {x.TenantId,x.Id}).Take(200).ToListAsync(stoppingToken);
                if(config.GetValue<bool>("MediaProtection:Drm:CleanupEnabled"))
                {
                    var cleanup=await db.DrmPackagingJobs.AsNoTracking().Where(x=>x.CleanupStatus=="Pending" &&
                        x.CleanupNextUtc<=now && (x.LeaseUntilUtc==null || x.LeaseUntilUtc<=now))
                        .OrderBy(x=>x.CleanupNextUtc).ThenBy(x=>x.Id).Select(x=>new {x.TenantId,x.Id}).Take(10).ToListAsync(stoppingToken);
                    foreach(var item in cleanup)
                    {
                        await using var cleanupScope=scopes.CreateAsyncScope();
                        var processor=cleanupScope.ServiceProvider.GetRequiredService<DrmCleanupProcessor>();
                        try { await processor.RunAsync(item.TenantId,item.Id,stoppingToken); }
                        catch(Exception ex) when(!stoppingToken.IsCancellationRequested)
                        // Deliberate redaction: provider/DB exceptions may include credentials or signed URLs.
#pragma warning disable S6667
                        { logger.LogWarning("DRM cleanup {JobId} failed: {ErrorType}",item.Id,ex.GetType().Name); }
#pragma warning restore S6667
                    }
                }
                foreach(var job in jobs.GroupBy(x=>x.TenantId).SelectMany(g=>g.Take(2)).Take(10))
                {
                    await using var jobScope=scopes.CreateAsyncScope();
                    var processor=jobScope.ServiceProvider.GetRequiredService<DrmPackagingProcessor>();
                    try { await processor.RunAsync(job.TenantId,job.Id,stoppingToken); }
                    catch(Exception ex) when(!stoppingToken.IsCancellationRequested)
                    // Deliberate redaction: provider/DB exceptions may include credentials or signed URLs.
#pragma warning disable S6667
                    { logger.LogWarning("DRM packaging job {JobId} failed: {ErrorType}",job.Id,ex.GetType().Name); }
#pragma warning restore S6667
                }
            }
            catch(OperationCanceledException) when(stoppingToken.IsCancellationRequested) { break; }
            // Deliberate redaction: provider/DB exceptions may include credentials or signed URLs.
#pragma warning disable S6667
            catch(Exception ex) { logger.LogWarning("DRM packaging sweep failed: {ErrorType}",ex.GetType().Name); }
#pragma warning restore S6667
        } while(await timer.WaitForNextTickAsync(stoppingToken));
    }
}
