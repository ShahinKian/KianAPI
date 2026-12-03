using Amazon.S3.Model;
using System.Diagnostics;

namespace Kian.InternetRadio.Api.Platform.Infrastructure;

public sealed class StorageHealthWorker(MediaStorageRouter router,StorageHealthRegistry health) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer=new PeriodicTimer(TimeSpan.FromSeconds(30));
        do
        {
            foreach(var code in router.Codes)
            {
                if(stoppingToken.IsCancellationRequested) return;
                using var deadline=CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
                deadline.CancelAfter(TimeSpan.FromSeconds(5));
                var watch=Stopwatch.StartNew();
                try
                {
                    var target=router.Resolve(code);
                    await target.Client.ListObjectsV2Async(new ListObjectsV2Request
                    { BucketName=target.Options.Bucket,Prefix="health/",MaxKeys=1 },deadline.Token);
                    health.Success(code,watch.ElapsedMilliseconds);
                }
                catch(Exception) when(!stoppingToken.IsCancellationRequested) { health.Failure(code); }
            }
        } while(await timer.WaitForNextTickAsync(stoppingToken));
    }
}
