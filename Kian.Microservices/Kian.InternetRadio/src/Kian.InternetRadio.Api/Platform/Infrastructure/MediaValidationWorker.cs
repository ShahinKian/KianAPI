using System.Diagnostics;
using System.Text.Json;
using Amazon.S3;
using Amazon.S3.Model;
using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace Kian.InternetRadio.Api.Platform.Infrastructure;

public sealed class MediaValidationWorker(ConnectionFactory factory, IServiceScopeFactory scopes, MediaStorageRouter router, HlsTranscoder transcoder, MediaPreviewGenerator previews, MediaProcessingLease leases, DerivativeReservationService reservations, IConfiguration config, ILogger<MediaValidationWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using var connection = await factory.CreateConnectionAsync(stoppingToken);
                await using var channel = await connection.CreateChannelAsync(new CreateChannelOptions(publisherConfirmationsEnabled: true, publisherConfirmationTrackingEnabled: true), stoppingToken);
                await channel.ExchangeDeclareAsync("kian.events", ExchangeType.Topic, durable: true, cancellationToken: stoppingToken);
                await channel.QueueDeclareAsync("kian.media.uploaded", durable: true, exclusive: false, autoDelete: false, cancellationToken: stoppingToken);
                await channel.QueueBindAsync("kian.media.uploaded", "kian.events", "media.uploaded", cancellationToken: stoppingToken);
                await channel.QueueDeclareAsync("kian.media.dead", durable:true, exclusive:false, autoDelete:false,cancellationToken:stoppingToken);
                await channel.BasicQosAsync(0, 1, false, stoppingToken);
                var consumer = new AsyncEventingBasicConsumer(channel);
                consumer.ReceivedAsync += async (_, delivery) =>
                {
                    try
                    {
                        PlatformEvent? message;
                        try { message=JsonSerializer.Deserialize<PlatformEvent>(delivery.Body.Span); }
                        catch (JsonException) { message=null; }
                        if (message is null || !string.Equals(message.Type, "media.uploaded", StringComparison.Ordinal) || message.TenantId==Guid.Empty)
                        {
                            await channel.BasicPublishAsync("","kian.media.dead",mandatory:true,
                                basicProperties:new BasicProperties { Persistent=true,ContentType="application/json" },
                                body:JsonSerializer.SerializeToUtf8Bytes(new { reason="InvalidEnvelope",receivedUtc=DateTimeOffset.UtcNow }),
                                cancellationToken:stoppingToken);
                            await channel.BasicAckAsync(delivery.DeliveryTag,false,stoppingToken);
                            return;
                        }
                        if (!await ProcessAsync(message, stoppingToken))
                        {
                            await Task.Delay(TimeSpan.FromSeconds(15), stoppingToken);
                            await channel.BasicNackAsync(delivery.DeliveryTag,false,requeue:true,cancellationToken:stoppingToken);
                            return;
                        }
                        await PublishFailureAsync(channel,message,stoppingToken);
                        await channel.BasicAckAsync(delivery.DeliveryTag, false, stoppingToken);
                    }
                    catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
                    {
                        // Deliberate redaction: provider/DB exceptions may include credentials or signed URLs.
#pragma warning disable S6667
                        logger.LogError("Media validation failed: {ErrorType}", ex.GetType().Name);
#pragma warning restore S6667
                        await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
                        await channel.BasicNackAsync(delivery.DeliveryTag, false, requeue: true, cancellationToken: stoppingToken);
                    }
                };
                await channel.BasicConsumeAsync("kian.media.uploaded", false, consumer, stoppingToken);
                while (connection.IsOpen && channel.IsOpen)
                    await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogError(ex, "Media worker disconnected");
                await Task.Delay(TimeSpan.FromSeconds(10), stoppingToken);
            }
        }
    }

    private async Task PublishFailureAsync(IChannel channel,PlatformEvent message,CancellationToken ct)
    {
        Guid asset;
        try
        {
            using var payload=JsonDocument.Parse(message.Payload);
            asset=payload.RootElement.GetProperty("assetId").GetGuid();
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or KeyNotFoundException or FormatException or ArgumentNullException)
        {
            await channel.BasicPublishAsync("","kian.media.dead",mandatory:true,
                basicProperties:new BasicProperties { Persistent=true,MessageId=message.Id.ToString("N") },
                body:JsonSerializer.SerializeToUtf8Bytes(new { message.Id,message.TenantId,reason="InvalidPayload" }),cancellationToken:ct);
            return;
        }
        await using var scope=scopes.CreateAsyncScope();
        var db=scope.ServiceProvider.GetRequiredService<MediaAssetDbContext>();
        var failed=await db.Assets.AsNoTracking().AnyAsync(x=>x.TenantId==message.TenantId && x.Id==asset && (x.Status=="Failed" || (x.Status=="Ready" && !x.ReprocessRequested && x.ProcessingError!=null)),ct);
        if (!failed) return;
        await channel.BasicPublishAsync("","kian.media.dead",mandatory:true,
            basicProperties:new BasicProperties { Persistent=true,MessageId=message.Id.ToString("N") },
            body:JsonSerializer.SerializeToUtf8Bytes(new { message.Id,message.TenantId,assetId=asset,reason="AttemptsExhausted" }),cancellationToken:ct);
    }

    private async Task<bool> ProcessAsync(PlatformEvent message,CancellationToken ct)
    {
        if (!string.Equals(message.Type, "media.uploaded", StringComparison.Ordinal)) return true;
        Guid asset;
        try
        {
            using var payload=JsonDocument.Parse(message.Payload);
            asset=payload.RootElement.GetProperty("assetId").GetGuid();
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or KeyNotFoundException or FormatException or ArgumentNullException)
        {
            // Deliberate redaction: provider/DB exceptions may include credentials or signed URLs.
#pragma warning disable S6667
            logger.LogWarning("Discarded malformed media event {EventId}",message.Id);
#pragma warning restore S6667
            return true;
        }
        var lease=await leases.AcquireAsync(message.TenantId,asset,ct);
        if (lease is null) return !await leases.IsPendingAsync(message.TenantId,asset,ct);
        using var job=CancellationTokenSource.CreateLinkedTokenSource(ct);
        job.CancelAfter(MediaProcessingLease.JobLimit);
        using var heartbeatStop=CancellationTokenSource.CreateLinkedTokenSource(ct);
        var heartbeat=HeartbeatAsync(message.TenantId,asset,lease.Value,job,heartbeatStop.Token);
        try { await ValidateAsync(message.TenantId,asset,lease.Value,job.Token); }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            var error=ex.GetType().Name;
            await leases.FailAsync(message.TenantId,asset,lease.Value,error.Length>100?error[..100]:error,ct);
            // Deliberate redaction: provider/DB exceptions may include credentials or signed URLs.
#pragma warning disable S6667
            logger.LogWarning("Media attempt failed for {AssetId}: {ErrorType}",asset,error);
#pragma warning restore S6667
        }
        finally
        {
            await heartbeatStop.CancelAsync();
            await heartbeat;
        }
        return !await leases.IsPendingAsync(message.TenantId,asset,ct);
    }

    private async Task HeartbeatAsync(Guid tenant,Guid asset,Guid lease,CancellationTokenSource job,CancellationToken ct)
    {
        using var timer=new PeriodicTimer(TimeSpan.FromSeconds(45));
        try
        {
            while (await timer.WaitForNextTickAsync(ct))
            {
                if (!await leases.RenewAsync(tenant,asset,lease,ct))
                {
                    await job.CancelAsync();
                    return;
                }
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { /* Cancellation is expected on this shutdown/timeout path. */ }
        catch (Exception ex)
        {
            // Deliberate redaction: provider/DB exceptions may include credentials or signed URLs.
#pragma warning disable S6667
            logger.LogWarning("Media lease renewal failed for {AssetId}: {ErrorType}",asset,ex.GetType().Name);
#pragma warning restore S6667
            await job.CancelAsync();
        }
    }

    private static async Task SaveFencedAsync(MediaAssetDbContext db,MediaAsset row,Guid lease,CancellationToken ct)
    {
        // Acquire the row under a serializable transaction so heartbeat cannot change
        // its rowversion between the ownership check and the final SaveChanges.
        await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
        var now=DateTimeOffset.UtcNow;
        var persisted=await db.Assets.AsNoTracking().SingleOrDefaultAsync(x=>x.TenantId==row.TenantId &&
            x.Id==row.Id && (x.Status=="Uploaded" || (x.Status=="Ready" && x.ReprocessRequested)) && x.ProcessingLeaseId==lease &&
            x.ProcessingLeaseUntilUtc>now,ct);
        if (persisted is null) throw new InvalidOperationException("Processing lease lost.");
        db.Entry(row).Property(x=>x.RowVersion).OriginalValue=persisted.RowVersion;
        // Force clearing lease fields even when their tracked values were stale.
        db.Entry(row).Property(x=>x.ProcessingLeaseId).IsModified=true;
        db.Entry(row).Property(x=>x.ProcessingLeaseUntilUtc).IsModified=true;
        var replacements=db.ChangeTracker.Entries<MediaVariant>().Where(e=>e.State==EntityState.Added && string.Equals(e.Entity.Format, "HLS", StringComparison.Ordinal)).ToArray();
        if (replacements.Length>0)
        {
            await db.Variants.Where(x=>x.TenantId==row.TenantId && x.AssetId==row.Id && x.Format=="HLS" && x.IsActive)
                .ExecuteUpdateAsync(s=>s.SetProperty(x=>x.IsActive,false).SetProperty(x=>x.RetiredUtc,(DateTimeOffset?)now),ct);
        }
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
    }

    private async Task ValidateAsync(Guid tenant,Guid asset,Guid lease,CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<MediaAssetDbContext>();
        var row = await db.Assets.SingleOrDefaultAsync(x => x.TenantId == tenant && x.Id == asset && x.ProcessingLeaseId == lease, ct);
        if (row is null || (!string.Equals(row.Status, "Uploaded", StringComparison.Ordinal) && !(string.Equals(row.Status, "Ready", StringComparison.Ordinal) && row.ReprocessRequested))) return;
        var reprocess=row.ReprocessRequested;
        if(reprocess && !config.GetValue<bool>("MediaWorker:HlsEnabled")) throw new InvalidOperationException("HLS processing is disabled.");
        await ValidateStorageAsync(db,row,tenant,ct);
        var (storage,options)=router.Resolve(row.StorageLocationCode);
        var key = $"tenants/{row.TenantId:D}/assets/{row.Id:D}/original";
        if (!string.Equals(row.StorageKey, key, StringComparison.Ordinal)) throw new InvalidDataException("Invalid storage key.");
        var workDir=PrepareWorkspace(row);
        var file = Path.Combine(workDir, Guid.NewGuid().ToString("N"));
        var logoPath=file+".logo";
        try
        {
            using var downloadTimeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            downloadTimeout.CancelAfter(TimeSpan.FromMinutes(Math.Clamp(config.GetValue("MediaWorker:DownloadTimeoutMinutes",60),5,240)));
            using var response = await storage.GetObjectAsync(new GetObjectRequest { BucketName = options.Bucket, Key = key }, downloadTimeout.Token);
            if (response.ContentLength != row.SizeBytes || response.ContentLength > 20L * 1024 * 1024 * 1024)
            {
                if(reprocess) throw new InvalidDataException("Original size mismatch.");
                row.Status = "Rejected"; row.ProcessingLeaseId=null; row.ProcessingLeaseUntilUtc=null; await SaveFencedAsync(db,row,lease,ct); return;
            }
            await using (var output = new FileStream(file, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                await response.ResponseStream.CopyToAsync(output, downloadTimeout.Token);
            await RunProbeAsync(db,row,tenant,asset,lease,reprocess,file,logoPath,ct);
        }
        finally { File.Delete(file); File.Delete(logoPath); }
    }

    private async Task RunProbeAsync(MediaAssetDbContext db,MediaAsset row,Guid tenant,Guid asset,Guid lease,bool reprocess,string file,string logoPath,CancellationToken ct)
    {
        var info=CreateProbeInfo(file);
        using var process = Process.Start(info) ?? throw new InvalidOperationException("ffprobe did not start.");
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(30));
        try
        {
            var stdout = process.StandardOutput.ReadToEndAsync(timeout.Token);
            var stderr = process.StandardError.ReadToEndAsync(timeout.Token);
            await process.WaitForExitAsync(timeout.Token);
            var result = await stdout; _ = await stderr;
            await ProcessProbeAsync(db,row,tenant,asset,lease,reprocess,file,logoPath,process.ExitCode,result,ct);
        }
        finally
        {
            if (!process.HasExited) { process.Kill(entireProcessTree: true); await process.WaitForExitAsync(CancellationToken.None); }
        }
    }

    private async Task ValidateStorageAsync(MediaAssetDbContext db,MediaAsset row,Guid tenant,CancellationToken ct)
    {
        if(!await StorageRegionPolicy.AllowsAsync(db,tenant,row.StorageLocationCode,ct))
            throw new InvalidOperationException("Storage country not permitted.");
        var requiredCountry=await db.StorageRegions.AsNoTracking().Where(x=>x.TenantId==tenant).Select(x=>x.Country).SingleOrDefaultAsync(ct);
        if(requiredCountry is not null && !string.Equals(config["MediaWorker:Country"],requiredCountry,StringComparison.Ordinal))
            throw new InvalidOperationException("Worker country not permitted.");
    }

    private string PrepareWorkspace(MediaAsset row)
    {
        var workDir = Path.GetFullPath(config["MediaWorker:InputDirectory"] ?? Path.GetTempPath());
        Directory.CreateDirectory(workDir);
        var available = new DriveInfo(Path.GetPathRoot(workDir)!).AvailableFreeSpace;
        if (row.SizeBytes <= 0 || available < row.SizeBytes + 1024L * 1024 * 1024)
            throw new IOException("Insufficient media workspace.");
        return workDir;
    }

    private static ProcessStartInfo CreateProbeInfo(string file)
    {
        var info = new ProcessStartInfo("ffprobe")
        {
            UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true
        };
        foreach (var arg in new[] { "-v", "error", "-protocol_whitelist", "file,pipe", "-show_entries", "stream=index,codec_type,codec_name,width,height,sample_aspect_ratio:stream_tags=language,rotate:stream_side_data=rotation:stream_disposition=default,original,dub,visual_impaired,hearing_impaired,forced:format=format_name,duration", "-of", "json", file })
            info.ArgumentList.Add(arg);
        return info;
    }

    private async Task ProcessProbeAsync(MediaAssetDbContext db,MediaAsset row,Guid tenant,Guid asset,Guid lease,bool reprocess,string file,string logoPath,int exitCode,string result,CancellationToken ct)
    {
        var valid=false;
        IReadOnlyList<MediaTrack> tracks=[];
        if(exitCode==0)(valid,tracks)=ReadProbeMetadata(row,result);
        if(reprocess && !valid) throw new InvalidDataException("Original validation failed.");
        var previousReservation=row.ReservedDerivativeBytes;
        var budget=valid?await ReserveDerivativeAsync(db,row,tenant,asset,lease,previousReservation,tracks,ct):long.MaxValue;
        var watermark=await LoadWatermarkAsync(db,row,tenant,valid,logoPath,ct);
        await GenerateHlsAsync(db,row,file,logoPath,watermark,reprocess,valid,budget,tracks,ct);
        await HashAndPreviewAsync(db,row,file,valid,ct);
        row.Status = valid ? "Ready" : "Rejected";
        row.ReprocessRequested=false; row.RequestedMaxHeight=null;
        if (valid) row.ReservedDerivativeBytes=previousReservation;
        row.ProcessingLeaseId=null; row.ProcessingLeaseUntilUtc=null; row.ProcessingError=null;
        await SaveFencedAsync(db,row,lease,ct);
    }

    private static (bool Valid,IReadOnlyList<MediaTrack> Tracks) ReadProbeMetadata(MediaAsset row,string result)
    {
        using var probe = JsonDocument.Parse(result);
        var streamRows = probe.RootElement.GetProperty("streams").EnumerateArray().ToArray();
        var tracks=MediaTrack.Read(streamRows);
        var streams = streamRows
            .Select(x => x.GetProperty("codec_type").GetString()).ToArray();
        var format = probe.RootElement.GetProperty("format").GetProperty("format_name").GetString() ?? "";
        var formats = format.Split(',');
        var valid = row.ContentType switch
        {
            "audio/mpeg" => streams.Contains("audio") && formats.Contains("mp3"),
            "audio/wav" => streams.Contains("audio") && formats.Contains("wav"),
            "audio/mp4" => streams.Contains("audio") && formats.Contains("mp4") && !streams.Contains("video"),
            "video/mp4" => streams.Contains("video") && formats.Contains("mp4"),
            "video/webm" => streams.Contains("video") && formats.Contains("webm"),
            "image/jpeg" => streams.Contains("video") && formats.Contains("jpeg_pipe"),
            "image/png" => streams.Contains("video") && formats.Contains("png_pipe"),
            "image/webp" => streams.Contains("video") && formats.Contains("webp_pipe"),
            _ => false
        };
        if (valid && !row.ContentType.StartsWith("image/", StringComparison.Ordinal))
        {
            var metadata = probe.RootElement.GetProperty("format");
            valid = metadata.TryGetProperty("duration", out var d) &&
                double.TryParse(d.GetString(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var seconds) &&
                double.IsFinite(seconds) && seconds > 0 && seconds <= 86400;
            if (valid) row.DurationMilliseconds = (long)Math.Ceiling(double.Parse(d.GetString()!, System.Globalization.CultureInfo.InvariantCulture) * 1000);
        }
        if(valid) ReadDimensions(row,streamRows);
        return (valid,tracks);
    }

    private static void ReadDimensions(MediaAsset row,JsonElement[] streamRows)
    {
        var video = streamRows.FirstOrDefault(x => string.Equals(x.GetProperty("codec_type").GetString(), "video", StringComparison.Ordinal));
        if (video.ValueKind != JsonValueKind.Undefined)
        {
            if (video.TryGetProperty("width", out var w)) row.Width = w.GetInt32();
            if (video.TryGetProperty("height", out var h)) row.Height = h.GetInt32();
            var rotation=0;
            if (video.TryGetProperty("side_data_list",out var sideData))
                foreach(var data in sideData.EnumerateArray())
                    if(data.TryGetProperty("rotation",out var r) && r.TryGetInt32(out var angle)) rotation=angle;
            if (rotation==0 && video.TryGetProperty("tags",out var tags) && tags.TryGetProperty("rotate",out var tag))
                int.TryParse(tag.GetString(),System.Globalization.NumberStyles.Integer,System.Globalization.CultureInfo.InvariantCulture,out rotation);
            if (Math.Abs(rotation%180)==90) (row.Width,row.Height)=(row.Height,row.Width);
        }
    }

    private async Task<long> ReserveDerivativeAsync(MediaAssetDbContext db,MediaAsset row,Guid tenant,Guid asset,Guid lease,long previousReservation,IReadOnlyList<MediaTrack> tracks,CancellationToken ct)
    {
        var budget=await reservations.ReserveAsync(row.TenantId,row.Id,lease,row.DurationMilliseconds??0,
            row.Width,row.Height,row.ContentType,ct,tracks.Count(x=>string.Equals(x.Kind, "audio", StringComparison.Ordinal)),tracks.Count(x=>string.Equals(x.Kind, "subtitle", StringComparison.Ordinal)));
        // Reservation updates rowversion in a separate context. Refresh concurrency state only.
        var persisted=await db.Assets.AsNoTracking().SingleAsync(x=>x.TenantId==tenant && x.Id==asset && x.ProcessingLeaseId==lease,ct);
        db.Entry(row).Property(x=>x.RowVersion).OriginalValue=persisted.RowVersion;
        row.ReservedDerivativeBytes=persisted.ReservedDerivativeBytes;
        if(budget!=long.MaxValue) budget=Math.Max(0,budget-previousReservation);
        db.Entry(row).Property(x=>x.ReservedDerivativeBytes).OriginalValue=persisted.ReservedDerivativeBytes;
        return budget;
    }

    private async Task<MediaWatermarkPolicy?> LoadWatermarkAsync(MediaAssetDbContext db,MediaAsset row,Guid tenant,bool valid,string logoPath,CancellationToken ct)
    {
        var watermark=valid && row.ContentType.StartsWith("video/",StringComparison.Ordinal)
            ? await db.WatermarkPolicies.AsNoTracking().SingleOrDefaultAsync(x=>x.TenantId==tenant,ct):null;
        if(watermark?.Enabled==true && watermark.LogoAssetId is Guid logoId)
        {
            var logo=await db.Assets.AsNoTracking().SingleOrDefaultAsync(x=>x.TenantId==tenant && x.Id==logoId &&
                x.Status=="Ready" && (x.ContentType=="image/png" || x.ContentType=="image/jpeg" || x.ContentType=="image/webp") &&
                x.SizeBytes<=5*1024*1024 && x.Width>0 && x.Width<=4096 && x.Height>0 && x.Height<=4096,ct);
            if(logo is null || !string.Equals(logo.StorageKey, MultipartMediaStore.Key(tenant,logoId), StringComparison.Ordinal)) throw new InvalidDataException("Watermark logo unavailable.");
            if(!await StorageRegionPolicy.AllowsAsync(db,tenant,logo.StorageLocationCode,ct))throw new InvalidOperationException("Logo storage country not permitted.");
            var logoTarget=router.Resolve(logo.StorageLocationCode);
            using var image=await logoTarget.Client.GetObjectAsync(new GetObjectRequest { BucketName=logoTarget.Options.Bucket,Key=logo.StorageKey },ct);
            if(image.ContentLength!=logo.SizeBytes) throw new InvalidDataException("Watermark logo size changed.");
            await using var target=File.Create(logoPath);
            await image.ResponseStream.CopyToAsync(target,ct);
        }
        return watermark;
    }

    private async Task GenerateHlsAsync(MediaAssetDbContext db,MediaAsset row,string file,string logoPath,MediaWatermarkPolicy? watermark,bool reprocess,bool valid,long budget,IReadOnlyList<MediaTrack> tracks,CancellationToken ct)
    {
        if(watermark?.Enabled==true && !config.GetValue<bool>("MediaWorker:HlsEnabled"))
            throw new InvalidOperationException("Watermark requires HLS processing.");
        if (valid && config.GetValue<bool>("MediaWorker:HlsEnabled") &&
            (row.ContentType.StartsWith("audio/", StringComparison.Ordinal) || row.ContentType.StartsWith("video/", StringComparison.Ordinal)) &&
            (reprocess || !await db.Variants.AnyAsync(x => x.TenantId == row.TenantId && x.AssetId == row.Id && x.Format == "HLS" && x.IsActive, ct)))
        {
            var transcodeBudget=budget;
            if(budget!=long.MaxValue)
            {
                var previewReserve=config.GetValue<bool>("MediaWorker:PreviewsEnabled")?5*1024*1024:0;
                transcodeBudget=Math.Max(0,budget-previewReserve);
            }
            db.Variants.Add(await transcoder.CreateAsync(row, file, ct, transcodeBudget,tracks,watermark,File.Exists(logoPath)?logoPath:null));
        }
    }

    private async Task HashAndPreviewAsync(MediaAssetDbContext db,MediaAsset row,string file,bool valid,CancellationToken ct)
    {
        if (valid)
        {
            await using var input = File.OpenRead(file);
            row.Sha256 = Convert.ToHexString(await System.Security.Cryptography.SHA256.HashDataAsync(input,ct));
        }
        if (valid && config.GetValue<bool>("MediaWorker:PreviewsEnabled"))
        {
            var format = row.ContentType.StartsWith("video/",StringComparison.Ordinal) ? "Thumbnail" : "Waveform";
            if (!await db.Variants.AnyAsync(x=>x.TenantId==row.TenantId && x.AssetId==row.Id && x.Format==format,ct))
            {
                try
                {
                    var preview = await previews.CreateAsync(row,file,ct);
                    if (preview is not null) db.Variants.Add(preview);
                }
                catch (Exception ex) when (!ct.IsCancellationRequested)
                {
                    // Deliberate redaction: provider/DB exceptions may include credentials or signed URLs.
#pragma warning disable S6667
                    logger.LogWarning("Optional preview failed for asset {AssetId}: {ErrorType}",row.Id,ex.GetType().Name);
#pragma warning restore S6667
                }
            }
        }
    }
}
