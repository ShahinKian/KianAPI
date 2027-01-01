using System.Security.Cryptography;

namespace Kian.InternetRadio.Api.Platform.Infrastructure;

public sealed class HlsDerivedKeyCacheSweeper(HlsDerivedKeyCache cache) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer=new PeriodicTimer(TimeSpan.FromSeconds(2));
        while(await timer.WaitForNextTickAsync(stoppingToken)) cache.Sweep();
    }
}
