#nullable enable
using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;
namespace Kian.InternetRadio.Api.Platform;
// Reconcile known provider IDs only. Never retry StartEgress after an ambiguous response.
internal sealed class ClassroomCaptureRecoveryWorker(IServiceScopeFactory scopes,IConfiguration config,ILogger<ClassroomCaptureRecoveryWorker> logger):BackgroundService
{
    internal static IQueryable<ClassroomCapture> Due(LearningDbContext db,DateTimeOffset now)
    {
        var stale=now.AddMinutes(-2);
        return db.ClassroomCaptures.Where(x=>x.ProviderId!=null && x.TerminalEvidenceUtc==null && x.AutomaticStopAttempts<12 &&
            (x.NextStopCheckUtc==null || x.NextStopCheckUtc<=now) &&
            (x.State=="Accepted" || x.State=="StopUncertain" || (x.State=="Stopping" && x.UpdatedUtc<=stale)) &&
            (!db.ClassroomSessions.Any(s=>s.TenantId==x.TenantId && s.CourseId==x.CourseId && s.Id==x.SessionId && s.Status=="Scheduled" && s.EndsUtc>now) ||
             !db.ClassroomInteractivePolicies.Any(p=>p.TenantId==x.TenantId && p.CourseId==x.CourseId && p.SessionId==x.SessionId && p.Enabled) ||
             !db.Courses.Any(c=>c.TenantId==x.TenantId && c.Id==x.CourseId && c.Status=="Published")));
    }
    internal static async Task<int> Sweep(LearningDbContext db,DateTimeOffset now,Func<ClassroomCapture,CancellationToken,Task<bool>> stop,CancellationToken ct)
    {
        var candidates=await Due(db,now).AsNoTracking().OrderBy(x=>x.NextStopCheckUtc).ThenBy(x=>x.UpdatedUtc).Take(4).ToListAsync(ct);
        var claimed=0;
        foreach(var row in candidates)
        {
            var stamp=DateTimeOffset.UtcNow;
            var query=db.ClassroomCaptures.Where(x=>x.TenantId==row.TenantId && x.CourseId==row.CourseId && x.SessionId==row.SessionId);
            // Snapshot CAS prevents two workers claiming the same row. The next check is later than the bounded provider timeout.
            if(await Due(db,now).Where(x=>x.Id==row.Id && x.UpdatedUtc==row.UpdatedUtc && x.AutomaticStopAttempts==row.AutomaticStopAttempts)
                .ExecuteUpdateAsync(s=>s.SetProperty(x=>x.State,"Stopping").SetProperty(x=>x.UpdatedUtc,stamp)
                    .SetProperty(x=>x.AutomaticStopAttempts,x=>x.AutomaticStopAttempts+1)
                    .SetProperty(x=>x.NextStopCheckUtc,(DateTimeOffset?)stamp.AddMinutes(2)),ct)!=1)continue;
            claimed++;
            var accepted=await stop(row,ct);
            ClassroomOperationsMetrics.Record("capture-stop",accepted?"accepted":"uncertain");
            var finished=DateTimeOffset.UtcNow;
            await query.Where(x=>x.State=="Stopping" && x.UpdatedUtc==stamp && x.TerminalEvidenceUtc==null)
                .ExecuteUpdateAsync(s=>s.SetProperty(x=>x.State,accepted?"StopAccepted":"StopUncertain")
                    .SetProperty(x=>x.UpdatedUtc,finished).SetProperty(x=>x.NextStopCheckUtc,accepted?(DateTimeOffset?)null:finished.AddMinutes(2)),ct);
        }
        return claimed;
    }
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer=new PeriodicTimer(TimeSpan.FromSeconds(15));
        while(await timer.WaitForNextTickAsync(stoppingToken))
        {
            if(!config.GetValue<bool>("Learning:Interactive:CaptureAutomaticStopEnabled"))continue;
            try
            {
                await using var scope=scopes.CreateAsyncScope();
                var provider=ClassroomCaptureEndpoints.Settings(scope.ServiceProvider,config);
                if(provider is null)continue;
                await Sweep(scope.ServiceProvider.GetRequiredService<LearningDbContext>(),DateTimeOffset.UtcNow,async(row,ct)=>
                    await ClassroomCaptureEndpoints.Call(provider,"StopEgress",new{egress_id=row.ProviderId},
                        $"kian-{row.TenantId:N}-{row.CourseId:N}-{row.SessionId:N}",row.ProviderId,ct)!=null,stoppingToken);
            }
            catch(OperationCanceledException) when(stoppingToken.IsCancellationRequested){break;}
            // Deliberate redaction: provider/DB exceptions may include credentials or signed URLs.
#pragma warning disable S6667
            catch(Exception ex){logger.LogWarning("Classroom capture stop reconciliation failed ({ErrorType}).",ex.GetType().Name);}
#pragma warning restore S6667
        }
    }
}
