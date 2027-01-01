using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;
namespace Kian.InternetRadio.Api.Platform.Infrastructure;
public sealed class DrmVerificationWorker(IServiceScopeFactory scopes,IConfiguration config,ILogger<DrmVerificationWorker> logger):BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer=new PeriodicTimer(TimeSpan.FromSeconds(10));
        Guid? previousTenant=null;
        do
        {
            if(!config.GetValue<bool>("MediaProtection:Drm:VerificationWorkerEnabled")) continue;
            try
            {
                await using var scope=scopes.CreateAsyncScope();
                var db=scope.ServiceProvider.GetRequiredService<LibraryDbContext>();
                var now=DateTimeOffset.UtcNow;
                var due=db.DrmVerificationJobs.AsNoTracking().Where(x=>(x.Status=="Queued" || x.Status=="Processing") &&
                    (x.NextAttemptUtc==null || x.NextAttemptUtc<=now) && (x.LeaseUntilUtc==null || x.LeaseUntilUtc<=now))
                    ;
                var job=await due.OrderBy(x=>x.TenantId==previousTenant?1:0)
                    .ThenBy(x=>x.NextAttemptUtc??x.CreatedUtc).ThenBy(x=>x.Id)
                    .Select(x=>new {x.TenantId,x.Id}).FirstOrDefaultAsync(stoppingToken);
                if(job is not null)
                {
                    previousTenant=job.TenantId;
                    await scope.ServiceProvider.GetRequiredService<DrmVerificationProcessor>().RunAsync(job.TenantId,job.Id,stoppingToken);
                }
            }
            catch(OperationCanceledException) when(stoppingToken.IsCancellationRequested) { break; }
            // Deliberate redaction: provider/DB exceptions may include credentials or signed URLs.
#pragma warning disable S6667
            catch(Exception ex) { logger.LogWarning("DRM verification sweep failed: {ErrorType}",ex.GetType().Name); }
#pragma warning restore S6667
        } while(await timer.WaitForNextTickAsync(stoppingToken));
    }
}
