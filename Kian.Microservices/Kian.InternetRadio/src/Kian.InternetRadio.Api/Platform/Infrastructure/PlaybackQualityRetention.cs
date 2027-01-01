#nullable enable
using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Api.Platform.Infrastructure;

internal static class PlaybackQualityRetention
{
    // Do not remove deduplication records from renewable sessions.
    internal static async Task<int> PurgeBatchAsync(LibraryDbContext db,DateTimeOffset now,int days,int batchSize,CancellationToken ct)
    {
        if(days is <7 or >365)throw new ArgumentOutOfRangeException(nameof(days), "Retention must be between 7 and 365 days.");
        if(batchSize is <1 or >2000)throw new ArgumentOutOfRangeException(nameof(batchSize), "Batch size must be between 1 and 2000.");
        var cutoff=now.AddDays(-days);
        return await db.PlaybackQualityEvents.Where(e=>e.ReceivedUtc<cutoff &&
            db.PlaybackSessions.Any(s=>s.TenantId==e.TenantId && s.Id==e.SessionId &&
                (s.EndedUtc!=null || s.ExpiresUtc<=now)))
            .OrderBy(e=>e.ReceivedUtc).ThenBy(e=>e.TenantId).ThenBy(e=>e.SessionId).ThenBy(e=>e.EventId)
            .Take(batchSize).ExecuteDeleteAsync(ct);
    }
}
internal sealed class PlaybackQualityRetentionWorker(IServiceScopeFactory scopes,IConfiguration configuration,
    ILogger<PlaybackQualityRetentionWorker> logger):BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer=new PeriodicTimer(TimeSpan.FromMinutes(15));
        do
        {
            if(configuration.GetValue<bool>("PlaybackQuality:Retention:Enabled"))
            {
                var days=configuration.GetValue("PlaybackQuality:Retention:Days",30);
                if(days is <7 or >365)logger.LogWarning("Playback quality retention days must be between 7 and 365.");
                else
                {
                    try
                    {
                        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
                        timeout.CancelAfter(TimeSpan.FromSeconds(30));
                        await using var scope=scopes.CreateAsyncScope();
                        var db=scope.ServiceProvider.GetRequiredService<LibraryDbContext>();
                        var deleted=0;
                        for(var i=0;i<5;i++)
                        {
                            var count=await PlaybackQualityRetention.PurgeBatchAsync(db,DateTimeOffset.UtcNow,days,1000,timeout.Token);
                            deleted+=count;if(count<1000)break;
                        }
                        if(deleted>0)logger.LogInformation("Playback quality retention removed {Count} records.",deleted);
                    }
                    catch(OperationCanceledException) when(stoppingToken.IsCancellationRequested){return;}
                    // Deliberate redaction: provider/DB exceptions may include credentials or signed URLs.
#pragma warning disable S6667
                    catch(Exception ex){logger.LogWarning("Playback quality retention failed ({Type}); next interval will retry.",ex.GetType().Name);}
#pragma warning restore S6667
                }
            }
        }while(await timer.WaitForNextTickAsync(stoppingToken));
    }
}
