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
            try{await TickAsync(stoppingToken);}
            catch(OperationCanceledException) when(stoppingToken.IsCancellationRequested){break;}
            catch(Exception){logger.LogWarning("Live encoder probe iteration failed; will retry.");}
            await Task.Delay(TimeSpan.FromSeconds(5),stoppingToken);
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
        if(snapshotRoot is not null)
            await LiveRenditionCleanup.SweepAsync(db,snapshotRoot,now,ct);
        var rolling=config.GetValue<bool>("LiveStreaming:Transcoding:RollingProbeEnabled") && config.GetValue<bool>("LiveStreaming:Transcoding:OutputProbeEnabled");
        var videoEnabled=config.GetValue<bool>("LiveStreaming:Transcoding:VideoProbeEnabled") && config.GetValue<bool>("LiveStreaming:Transcoding:OutputProbeEnabled");
        var requiredUntil=now.AddSeconds(rolling||videoEnabled?28:12);
        // Only audio channels with observed publishers; per-publisher cooldown prevents tight retry loops.
        var candidate=await (from lease in db.LivePublisherLeases.AsNoTracking()
            join channel in db.LiveChannelRows.AsNoTracking() on new{lease.TenantId,Id=lease.ChannelId} equals new{channel.TenantId,channel.Id}
            where channel.Enabled && (channel.MediaKind=="Audio" || videoEnabled && channel.MediaKind=="Video") && lease.ConnectionId!=null &&
                lease.EndedUtc==null && lease.ExpiresUtc>requiredUntil && lease.LastReadyUtc>=fresh && lease.LastReadyUtc<=now &&
                db.LiveSourceRows.Any(s=>s.ChannelId==lease.ChannelId && s.Id==lease.SourceId && s.Enabled) &&
                db.LiveIngestCredentials.Any(k=>k.Id==lease.CredentialId && k.TenantId==lease.TenantId && k.ChannelId==lease.ChannelId && k.SourceId==lease.SourceId && k.RevokedUtc==null && k.ExpiresUtc>now) &&
                !db.LiveTranscodingLeases.Any(x=>x.PublisherLeaseId==lease.Id &&
                    (x.EndedUtc==null && x.ExpiresUtc>now || x.StartedUtc>now.AddSeconds(-30)))
            orderby lease.StartedUtc,lease.Id
            select new {lease.TenantId,lease.ChannelId,lease.SourceId,lease.Id,channel.MediaKind}).FirstOrDefaultAsync(ct);
        if(candidate is null)return;
        var admission=new LiveTranscodingAdmission(db);
        var profile=LiveTranscodingProfiles.Select("Audio",null,null,720,1)[0];
        var outputProbe=config.GetValue<bool>("LiveStreaming:Transcoding:OutputProbeEnabled");
        // Rolling probe uses a bounded longer initial transport window; never renew the transport itself.
        var video=candidate.MediaKind=="Video";
        rolling=rolling&&!video;
        var units=video?LiveVideoProbe.MaximumUnits:outputProbe?2:LiveTranscodingWorker.Cost([profile]);
        var global=config.GetValue("LiveStreaming:Transcoding:GlobalUnits",4);
        var tenant=config.GetValue("LiveStreaming:Transcoding:TenantUnits",2);
        var claim=await admission.ClaimAsync(candidate.TenantId,candidate.ChannelId,candidate.Id,workerId,units,global,tenant,ct,rolling||video?25:10);
        if(claim is null)return;
        await worker.RunReservedProbeAsync(admission,candidate.TenantId,candidate.ChannelId,candidate.Id,claim.Value,
            workerId,candidate.SourceId,profile,Path.GetTempPath(),ct,relaySecret,outputProbe,rolling,snapshotRoot,video);
    }
}
