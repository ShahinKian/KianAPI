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
            if(!CanCapture(archiveRoot,snapshotRoot,tenantBytes))return;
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
        if(capture && !await HasCaptureCapacityAsync(db,candidate.TenantId,tenantBytes,ct))return;
        await RunCandidateAsync(db,candidate.TenantId,candidate.ChannelId,candidate.Id,candidate.SourceId,candidate.MediaKind,relaySecret,archiveRoot,snapshotRoot,tenantBytes,rolling,capture,ct);
    }

    private async Task RunCandidateAsync(StreamingDbContext db,Guid tenantId,Guid channelId,Guid publisherId,Guid sourceId,string mediaKind,string relaySecret,string? archiveRoot,string? snapshotRoot,long tenantBytes,bool rolling,bool capture,CancellationToken ct)
    {
        var admission=new LiveTranscodingAdmission(db);
        var profile=LiveTranscodingProfiles.Select("Audio",null,null,720,1)[0];
        var outputProbe=config.GetValue<bool>("LiveStreaming:Transcoding:OutputProbeEnabled");
        // Rolling probe uses a bounded longer initial transport window; never renew the transport itself.
        var video=string.Equals(mediaKind, "Video", StringComparison.Ordinal);
        rolling=rolling&&!video;
        var units=LiveVideoProbe.MaximumUnits;
        if(!video)units=outputProbe?2:LiveTranscodingWorker.Cost([profile]);
        var global=config.GetValue("LiveStreaming:Transcoding:GlobalUnits",4);
        var tenant=config.GetValue("LiveStreaming:Transcoding:TenantUnits",2);
        var claim=await admission.ClaimAsync(tenantId,channelId,publisherId,workerId,units,global,tenant,ct,rolling||video||capture?25:10);
        if(claim is null)return;
        await worker.RunReservedProbeAsync(admission,tenantId,channelId,publisherId,claim.Value,
            workerId,sourceId,profile,Path.GetTempPath(),ct,relaySecret,outputProbe,rolling,snapshotRoot,video,capture);
        await ArchiveAsync(db,archiveRoot,snapshotRoot,tenantId,channelId,publisherId,claim.Value,tenantBytes,rolling,video,ct);
    }

    private static async Task<bool> HasCaptureCapacityAsync(StreamingDbContext db,Guid tenantId,long tenantBytes,CancellationToken ct)
    {
        var used=await db.LiveRecordingRows.Where(x=>x.TenantId==tenantId && x.Status!="Deleted").SumAsync(x=>(long?)x.SizeBytes,ct)??0;
        return DvrCapturePolicy.HasCapacity(used,tenantBytes);
    }

    private bool CanCapture(string? archiveRoot,string? snapshotRoot,long tenantBytes)
    {
        if(archiveRoot is null || snapshotRoot is null || !config.GetValue<bool>("LiveStreaming:Transcoding:OutputProbeEnabled"))return false;
        var minimum=config.GetValue<long>("LiveStreaming:Recording:MinimumFreeBytes",268435456);
        if(!DvrCapturePolicy.ValidLimits(tenantBytes,new DriveInfo(Path.GetPathRoot(Path.GetFullPath(archiveRoot))!).AvailableFreeSpace,minimum) ||
            !DvrCapturePolicy.ValidLimits(tenantBytes,new DriveInfo(Path.GetPathRoot(Path.GetFullPath(snapshotRoot))!).AvailableFreeSpace,minimum))return false;
        return true;
    }

    private static async Task ArchiveAsync(StreamingDbContext db,string? archiveRoot,string? snapshotRoot,Guid tenantId,Guid channelId,Guid publisherId,Guid generationId,long tenantBytes,bool rolling,bool video,CancellationToken ct)
    {
        if(archiveRoot is not null && snapshotRoot is not null &&
            await db.LiveChannelRows.AsNoTracking().AnyAsync(x=>x.TenantId==tenantId && x.Id==channelId && x.RecordingEnabled,ct))
        {
            var sourcePath=LiveRenditionSnapshot.DirectoryFor(snapshotRoot,tenantId,channelId,publisherId,generationId);
            if(sourcePath is not null && LiveRenditionSnapshot.SafeDirectory(sourcePath))
            {
                var target=LiveRenditionSnapshot.Provision(archiveRoot,tenantId,channelId,publisherId,generationId);
                if(target is not null && !Directory.Exists(target))
                {
                    using var copy=LiveRenditionOutput.Create(generationId);
                    foreach(var name in new DirectoryInfo(sourcePath).EnumerateFiles().Take(41).Select(file=>file.Name))
                    {
                        var bytes=await LiveRenditionSnapshot.ReadAsync(sourcePath,name,ct);
                        if(bytes is null)break;
                        await File.WriteAllBytesAsync(Path.Combine(copy.DirectoryPath,name),bytes,ct);
                    }
                    if(await LiveRenditionSnapshot.PublishAsync(copy,archiveRoot,tenantId,channelId,publisherId,generationId,rolling,ct,video) &&
                        !await LiveRecordingArchive.RegisterAsync(db,archiveRoot,tenantId,channelId,publisherId,generationId,tenantBytes,ct))
                        LiveRenditionSnapshot.DeleteGeneration(archiveRoot,tenantId,channelId,publisherId,generationId);
                }
            }
        }
    }
}
