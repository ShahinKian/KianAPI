using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Api.Platform.Infrastructure;

public sealed class HlsKeyRotationWorker(IServiceScopeFactory scopes,HlsSessionEncryption encryption,IConfiguration config,
    ILogger<HlsKeyRotationWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer=new PeriodicTimer(TimeSpan.FromSeconds(30));
        do
        {
            if(HlsKeyLifecycle.Enabled(config) && config.GetValue<bool>("MediaProtection:ScheduledKeyRotationEnabled"))
            {
                try { await RotateAsync(stoppingToken); }
                catch(OperationCanceledException) when(stoppingToken.IsCancellationRequested) { break; }
                // Deliberate redaction: provider/DB exceptions may include credentials or signed URLs.
#pragma warning disable S6667
                catch(Exception ex) { logger.LogWarning("Scheduled HLS rotation failed: {ErrorType}",ex.GetType().Name); }
#pragma warning restore S6667
            }
        } while(await timer.WaitForNextTickAsync(stoppingToken));
    }
    private async Task RotateAsync(CancellationToken ct)
    {
        await using var scope=scopes.CreateAsyncScope();
        var db=scope.ServiceProvider.GetRequiredService<LibraryDbContext>();
        await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
        var now=DateTimeOffset.UtcNow;
        var next=await db.HlsKeyVersions.Where(x=>x.Status=="Staged" && x.ScheduledActivationUtc!=null &&
            x.ScheduledActivationUtc<=now && x.ScheduledBy!=null)
            .OrderBy(x=>x.ScheduledActivationUtc).ThenBy(x=>x.Version).FirstOrDefaultAsync(ct);
        if(next is null) return;
        // Never activate missing material, even if its scheduled time has arrived.
        await encryption.ValidateMaterialAsync(next.Version,ct);
        var actor=next.ScheduledBy!.Value;
        var previous=await db.HlsKeyVersions.SingleOrDefaultAsync(x=>x.Status=="Active",ct);
        if(previous is not null)
        {
            previous.Status="Retired"; previous.RetiredUtc=now;
            db.HlsKeyLifecycleAudits.Add(new HlsKeyLifecycleAudit{Version=previous.Version,Action="AutoRetire",ActorId=actor,CreatedUtc=now});
            await db.SaveChangesAsync(ct);
        }
        next.Status="Active"; next.ActivatedUtc=now; next.ScheduledActivationUtc=null; next.ScheduledBy=null;
        db.HlsKeyLifecycleAudits.Add(new HlsKeyLifecycleAudit{Version=next.Version,Action="AutoActivate",ActorId=actor,CreatedUtc=now});
        await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
        logger.LogInformation("Scheduled HLS key version activated: {Version}",next.Version);
    }
}
