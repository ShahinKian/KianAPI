using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Kian.InternetRadio.Api.Platform.Infrastructure;

public sealed class WatermarkJobWorker(ConnectionFactory factory,IServiceScopeFactory scopes,MediaStorageRouter router,
    StorageHealthRegistry health,SessionWatermarkCache cache,WatermarkQueueReservation reservations,WatermarkJobQueue queue,IConfiguration config,ILogger<WatermarkJobWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while(!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using var connection=await factory.CreateConnectionAsync(stoppingToken);
                await using var channel=await connection.CreateChannelAsync(cancellationToken:stoppingToken);
                await WatermarkJobQueue.DeclareAsync(channel,stoppingToken);
                await channel.BasicQosAsync(0,1,false,stoppingToken);
                var consumer=new AsyncEventingBasicConsumer(channel);
                consumer.ReceivedAsync+=async (_,delivery)=>
                {
                    bool ok=false; bool transient=false; WatermarkJob? job=null;
                    try
                    {
                        if(delivery.Body.Length>4096) throw new InvalidDataException("Invalid job envelope.");
                        job=JsonSerializer.Deserialize<WatermarkJob>(delivery.Body.Span)
                            ??throw new InvalidDataException("Invalid job.");
                        if(job.ReservationId==Guid.Empty || job.Attempt is <1 or >3 || !await reservations.IsCurrentAsync(job,stoppingToken))
                        {
                            await channel.BasicNackAsync(delivery.DeliveryTag,false,false,stoppingToken);
                            return;
                        }
                        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
                        var remaining=job.DeadlineUtc-DateTimeOffset.UtcNow;
                        if(remaining>TimeSpan.Zero) timeout.CancelAfter(remaining<TimeSpan.FromSeconds(40)?remaining:TimeSpan.FromSeconds(40));
                        else await timeout.CancelAsync();
                        var result=await ProcessAsync(job,timeout.Token);
                        ok=result==1; transient=result==2;
                    }
                    catch(Exception ex) when(!stoppingToken.IsCancellationRequested)
                    // Deliberate redaction: provider/DB exceptions may include credentials or signed URLs.
#pragma warning disable S6667
                    { transient=true; logger.LogWarning("Watermark job failed: {ErrorType}",ex.GetType().Name); }
#pragma warning restore S6667
                    if(stoppingToken.IsCancellationRequested) return;
                    if(!ok && transient && job is not null && job.Attempt is >=1 and <3 &&
                        job.DeadlineUtc>DateTimeOffset.UtcNow.AddSeconds(5))
                    {
                        try
                        {
                            await queue.PublishAsync(job with {Attempt=job.Attempt+1},WatermarkJobQueue.Retry,stoppingToken);
                            await channel.BasicAckAsync(delivery.DeliveryTag,false,stoppingToken);
                            return;
                        }
                        catch(Exception ex) when(!stoppingToken.IsCancellationRequested)
                        // Deliberate redaction: provider/DB exceptions may include credentials or signed URLs.
#pragma warning disable S6667
                        { logger.LogWarning("Watermark retry publication failed: {ErrorType}",ex.GetType().Name); }
#pragma warning restore S6667
                    }
                    if(ok) await channel.BasicAckAsync(delivery.DeliveryTag,false,stoppingToken);
                    else await channel.BasicNackAsync(delivery.DeliveryTag,false,false,stoppingToken);
                    if(job is not null && job.ReservationId!=Guid.Empty) await reservations.ReleaseAsync(job);
                };
                await channel.BasicConsumeAsync(WatermarkJobQueue.Queue,false,consumer,stoppingToken);
                while(connection.IsOpen && channel.IsOpen) await Task.Delay(TimeSpan.FromSeconds(2),stoppingToken);
            }
            catch(OperationCanceledException) when(stoppingToken.IsCancellationRequested) { break; }
            catch(Exception ex) when(!stoppingToken.IsCancellationRequested)
            {
                // Deliberate redaction: provider/DB exceptions may include credentials or signed URLs.
#pragma warning disable S6667
                logger.LogWarning("Watermark worker disconnected: {ErrorType}",ex.GetType().Name);
#pragma warning restore S6667
                await Task.Delay(TimeSpan.FromSeconds(5),stoppingToken);
            }
        }
    }

    private async Task<int> ProcessAsync(WatermarkJob job,CancellationToken ct)
    {
        var now=DateTimeOffset.UtcNow;
        if(job.DeadlineUtc<=now || job.DeadlineUtc>now.AddSeconds(45) || job.TenantId==Guid.Empty ||
            job.SessionId==Guid.Empty || job.AssetId==Guid.Empty || job.VariantId==Guid.Empty ||
            job.SourceHash is not {Length:64} || !job.SourceHash.All(char.IsAsciiHexDigit) ||
            job.Segment is null || !Regex.IsMatch(job.Segment,@"^seg[0-9]{6}\.ts$", System.Text.RegularExpressions.RegexOptions.None, TimeSpan.FromSeconds(1)) ||
            (job.Rendition is not null && !Regex.IsMatch(job.Rendition,@"^v[0-9]{1,4}$", System.Text.RegularExpressions.RegexOptions.None, TimeSpan.FromSeconds(1)))) return 0;
        await using var scope=scopes.CreateAsyncScope();
        var library=scope.ServiceProvider.GetRequiredService<LibraryDbContext>();
        var media=scope.ServiceProvider.GetRequiredService<MediaAssetDbContext>();
        var session=await library.PlaybackSessions.AsNoTracking().SingleOrDefaultAsync(x=>x.TenantId==job.TenantId &&
            x.Id==job.SessionId && x.AssetId==job.AssetId && x.HlsVariantId==job.VariantId && x.MediaKind=="Video" &&
            x.EmbeddedWatermarkRequired && x.EndedUtc==null && x.ExpiresUtc>now,ct);
        if(session is null || !await PlaybackWatermark.IsCurrentAsync(library,session,ct) ||
            !await PlaybackAccess.IsPublishedAsync(library,job.TenantId,session.CenterId,session.ContentId,now,ct)) return 0;
        var asset=await media.Assets.AsNoTracking().SingleOrDefaultAsync(x=>x.TenantId==job.TenantId && x.Id==job.AssetId &&
            x.ContentId==session.ContentId && x.Status=="Ready",ct);
        var variant=await media.Variants.AsNoTracking().SingleOrDefaultAsync(x=>x.TenantId==job.TenantId && x.Id==job.VariantId &&
            x.AssetId==job.AssetId && x.Format=="HLS",ct);
        if(asset is null || variant is null || !string.Equals(variant.ObjectPrefix, $"tenants/{job.TenantId:D}/assets/{job.AssetId:D}/hls/{job.VariantId:D}/", StringComparison.Ordinal) ||
            (job.Rendition is null?!string.Equals(variant.ManifestName, "index.m3u8", StringComparison.Ordinal):!string.Equals(variant.ManifestName, "master.m3u8", StringComparison.Ordinal)) ||
            await media.VariantDisposals.AnyAsync(x=>x.TenantId==job.TenantId && x.VariantId==job.VariantId && x.Status=="Held",ct) ||
            await media.WatermarkPolicies.AnyAsync(x=>x.TenantId==job.TenantId && x.Enabled && (variant.WatermarkRevision==null || x.Revision!=variant.WatermarkRevision),ct)) return 0;
        var bytes=await HlsSegmentSource.ReadAsync(media,router,variant,(job.Rendition is null?"":job.Rendition+"/")+job.Segment,config,health,ct);
        if(bytes is null) return 2;
        if(!string.Equals(Convert.ToHexString(SHA256.HashData(bytes)),job.SourceHash,StringComparison.Ordinal)) return 0;
        // Only worker-side call may render in queued mode. The normal cache handles distributed leases.
        return await cache.RenderAsync(bytes,session,variant.Id,job.Rendition,job.Segment,ct,worker:true) is not null?1:2;
    }
}
