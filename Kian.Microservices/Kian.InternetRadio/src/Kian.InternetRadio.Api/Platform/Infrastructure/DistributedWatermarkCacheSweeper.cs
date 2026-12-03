namespace Kian.InternetRadio.Api.Platform.Infrastructure;

public sealed class DistributedWatermarkCacheSweeper(DistributedWatermarkCache cache,ILogger<DistributedWatermarkCacheSweeper> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer=new PeriodicTimer(TimeSpan.FromSeconds(15));
        do
        {
            try { await cache.SweepAsync(stoppingToken); }
            catch(OperationCanceledException) when(stoppingToken.IsCancellationRequested) { break; }
            catch(Exception ex) { logger.LogWarning("Watermark cache sweep failed: {ErrorType}",ex.GetType().Name); }
        } while(await timer.WaitForNextTickAsync(stoppingToken));
    }
}
