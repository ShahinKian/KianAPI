#nullable enable
using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Api.Platform;

// Opt-in, audio-only diagnostic worker. One probe per iteration; never publishes media.
internal sealed class LiveTranscodingScheduler(IServiceScopeFactory scopes,LiveTranscodingWorker worker,
    IConfiguration config,ILogger<LiveTranscodingScheduler> logger):BackgroundService
{
    private readonly Guid workerId=Guid.NewGuid();
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while(!stoppingToken.IsCancellationRequested)
        {
            try{await TickAsync(stoppingToken);LivePlatformMetrics.Iteration("completed");}
            catch(OperationCanceledException) when(stoppingToken.IsCancellationRequested){break;}
            // Deliberate redaction: provider/DB exceptions may include credentials or signed URLs.
#pragma warning disable S6667
            catch(Exception){LivePlatformMetrics.Iteration("failed");logger.LogWarning("Live encoder probe iteration failed; will retry.");}
#pragma warning restore S6667
            await Task.Delay(TimeSpan.FromSeconds(config.GetValue<bool>("LiveStreaming:Recording:SequentialCaptureEnabled")?1:5),stoppingToken);
        }
    }

    private async Task TickAsync(CancellationToken ct)
    {
        if(!config.GetValue<bool>("LiveStreaming:Transcoding:ProbeEnabled"))return;
        var relaySecret=config["LiveStreaming:Transcoding:RelaySecret"];
        if(relaySecret is not {Length:64} || !relaySecret.All(char.IsAsciiHexDigit))return;
        await using var scope=scopes.CreateAsyncScope();
        var db=scope.ServiceProvider.GetRequiredService<StreamingDbContext>();
        var now=DateTimeOffset.UtcNow;
        var fresh=now.AddSeconds(-12);
        var snapshotRoot=config.GetValue<bool>("LiveStreaming:Transcoding:SnapshotPublishingEnabled")
            ? config["LiveStreaming:Transcoding:SnapshotRoot"]:null;
        if(config.GetValue<bool>("LiveStreaming:Transcoding:SnapshotPublishingEnabled") &&
            (string.IsNullOrWhiteSpace(snapshotRoot) || !Path.IsPathFullyQualified(snapshotRoot) ||
             !LiveRenditionSnapshot.SafeDirectory(snapshotRoot)))return;
        var archiveRoot=config.GetValue<bool>("LiveStreaming:Recording:Enabled")?config["LiveStreaming:Recording:Root"]:null;
        if(archiveRoot is not null && (!Path.IsPathFullyQualified(archiveRoot) || !LiveRenditionSnapshot.SafeDirectory(archiveRoot) ||
            snapshotRoot is null || !DvrCapturePolicy.DistinctRoots(snapshotRoot,archiveRoot)))return;
        if(archiveRoot is not null)await LiveRecordingArchive.SweepAsync(db,archiveRoot,now,ct);
        if(snapshotRoot is not null)
            await LiveRenditionCleanup.SweepAsync(db,snapshotRoot,now,ct);
        var rolling=config.GetValue<bool>("LiveStreaming:Transcoding:RollingProbeEnabled") && config.GetValue<bool>("LiveStreaming:Transcoding:OutputProbeEnabled");
        var videoEnabled=config.GetValue<bool>("LiveStreaming:Transcoding:VideoProbeEnabled") && config.GetValue<bool>("LiveStreaming:Transcoding:OutputProbeEnabled");
        var capture=config.GetValue<bool>("LiveStreaming:Recording:SequentialCaptureEnabled");
        var tenantBytes=config.GetValue<long>("LiveStreaming:Recording:TenantBytes",67108864);
        if(capture)
        {
            if(archiveRoot is null || snapshotRoot is null || !config.GetValue<bool>("LiveStreaming:Transcoding:OutputProbeEnabled"))return;
            var minimum=config.GetValue<long>("LiveStreaming:Recording:MinimumFreeBytes",268435456);
            if(!DvrCapturePolicy.ValidLimits(tenantBytes,new DriveInfo(Path.GetPathRoot(Path.GetFullPath(archiveRoot))!).AvailableFreeSpace,minimum) ||
                !DvrCapturePolicy.ValidLimits(tenantBytes,new DriveInfo(Path.GetPathRoot(Path.GetFullPath(snapshotRoot))!).AvailableFreeSpace,minimum))return;
            rolling=false;
        }
        var requiredUntil=now.AddSeconds(rolling||videoEnabled||capture?28:12);
        var retryAfter=now.AddSeconds(capture?-2:-30);
        // Only audio channels with observed publishers; per-publisher cooldown prevents tight retry loops.
        var candidate=await (from lease in db.LivePublisherLeases.AsNoTracking()
            join channel in db.LiveChannelRows.AsNoTracking() on new{lease.TenantId,Id=lease.ChannelId} equals new{channel.TenantId,channel.Id}
            where channel.Enabled && (!capture || channel.RecordingEnabled && !channel.ClassroomOnly && channel.DvrSeconds>=60) && (channel.MediaKind=="Audio" || videoEnabled && channel.MediaKind=="Video") && lease.ConnectionId!=null &&
                lease.EndedUtc==null && lease.ExpiresUtc>requiredUntil && lease.LastReadyUtc>=fresh && lease.LastReadyUtc<=now &&
                db.LiveSourceRows.Any(s=>s.ChannelId==lease.ChannelId && s.Id==lease.SourceId && s.Enabled) &&
                db.LiveIngestCredentials.Any(k=>k.Id==lease.CredentialId && k.TenantId==lease.TenantId && k.ChannelId==lease.ChannelId && k.SourceId==lease.SourceId && k.RevokedUtc==null && k.ExpiresUtc>now) &&
                !db.LiveTranscodingLeases.Any(x=>x.PublisherLeaseId==lease.Id &&
                    (x.EndedUtc==null && x.ExpiresUtc>now || (capture?x.EndedUtc>retryAfter:x.StartedUtc>retryAfter)))
            orderby (db.LiveTranscodingLeases.Where(x=>x.PublisherLeaseId==lease.Id).Max(x=>(DateTimeOffset?)x.StartedUtc)??lease.StartedUtc),lease.Id
            select new {lease.TenantId,lease.ChannelId,lease.SourceId,lease.Id,channel.MediaKind}).FirstOrDefaultAsync(ct);
        if(candidate is null)return;
        if(capture)
        {
            var used=await db.LiveRecordingRows.Where(x=>x.TenantId==candidate.TenantId && x.Status!="Deleted").SumAsync(x=>(long?)x.SizeBytes,ct)??0;
            if(!DvrCapturePolicy.HasCapacity(used,tenantBytes))return;
        }
        var admission=new LiveTranscodingAdmission(db);
        var profile=LiveTranscodingProfiles.Select("Audio",null,null,720,1)[0];
        var outputProbe=config.GetValue<bool>("LiveStreaming:Transcoding:OutputProbeEnabled");
        // Rolling probe uses a bounded longer initial transport window; never renew the transport itself.
        var video=string.Equals(candidate.MediaKind, "Video", StringComparison.Ordinal);
        rolling=rolling&&!video;
        var units=video?LiveVideoProbe.MaximumUnits:outputProbe?2:LiveTranscodingWorker.Cost([profile]);
        var global=config.GetValue("LiveStreaming:Transcoding:GlobalUnits",4);
        var tenant=config.GetValue("LiveStreaming:Transcoding:TenantUnits",2);
        var claim=await admission.ClaimAsync(candidate.TenantId,candidate.ChannelId,candidate.Id,workerId,units,global,tenant,ct,rolling||video||capture?25:10);
        if(claim is null)return;
        await worker.RunReservedProbeAsync(admission,candidate.TenantId,candidate.ChannelId,candidate.Id,claim.Value,
            workerId,candidate.SourceId,profile,Path.GetTempPath(),ct,relaySecret,outputProbe,rolling,snapshotRoot,video,capture);
        if(archiveRoot is not null && snapshotRoot is not null &&
            await db.LiveChannelRows.AsNoTracking().AnyAsync(x=>x.TenantId==candidate.TenantId && x.Id==candidate.ChannelId && x.RecordingEnabled,ct))
        {
            var sourcePath=LiveRenditionSnapshot.DirectoryFor(snapshotRoot,candidate.TenantId,candidate.ChannelId,candidate.Id,claim.Value);
            if(sourcePath is not null && LiveRenditionSnapshot.SafeDirectory(sourcePath))
            {
                var target=LiveRenditionSnapshot.Provision(archiveRoot,candidate.TenantId,candidate.ChannelId,candidate.Id,claim.Value);
                if(target is not null && !Directory.Exists(target))
                {
                    using var copy=LiveRenditionOutput.Create(claim.Value);
                    foreach(var file in new DirectoryInfo(sourcePath).EnumerateFiles().Take(41))
                    {
                        var bytes=await LiveRenditionSnapshot.ReadAsync(sourcePath,file.Name,ct);
                        if(bytes is null)break;
                        await File.WriteAllBytesAsync(Path.Combine(copy.DirectoryPath,file.Name),bytes,ct);
                    }
                    if(await LiveRenditionSnapshot.PublishAsync(copy,archiveRoot,candidate.TenantId,candidate.ChannelId,candidate.Id,claim.Value,rolling,ct,video))
                    {
                        if(!await LiveRecordingArchive.RegisterAsync(db,archiveRoot,candidate.TenantId,candidate.ChannelId,candidate.Id,claim.Value,
                            tenantBytes,ct))
                            LiveRenditionSnapshot.DeleteGeneration(archiveRoot,candidate.TenantId,candidate.ChannelId,candidate.Id,claim.Value);
                    }
                }
            }
        }
    }
}
