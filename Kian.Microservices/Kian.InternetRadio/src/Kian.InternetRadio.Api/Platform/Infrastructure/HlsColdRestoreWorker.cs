using Amazon.S3;
using Amazon.S3.Model;
using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Api.Platform.Infrastructure;

public sealed class HlsColdRestoreWorker(IServiceScopeFactory scopes,MediaStorageRouter router,IConfiguration config,
    ILogger<HlsColdRestoreWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer=new PeriodicTimer(TimeSpan.FromMinutes(1));
        do
        {
            if(config.GetValue<bool>("MediaMaintenance:HlsColdRestoreEnabled"))
            {
                try { await SweepAsync(stoppingToken); }
                catch(OperationCanceledException) when(stoppingToken.IsCancellationRequested) { break; }
                // Deliberate redaction: provider/DB exceptions may include credentials or signed URLs.
#pragma warning disable S6667
                catch(Exception ex) { logger.LogWarning("HLS cold restore sweep failed: {ErrorType}",ex.GetType().Name); }
#pragma warning restore S6667
            }
        } while(await timer.WaitForNextTickAsync(stoppingToken));
    }
    private async Task SweepAsync(CancellationToken ct)
    {
        await using var scope=scopes.CreateAsyncScope();
        var db=scope.ServiceProvider.GetRequiredService<MediaAssetDbContext>();
        var now=DateTimeOffset.UtcNow;
        await db.HlsColdRestores.Where(x=>x.Status=="Available" && x.AvailableUntilUtc<=now)
            .ExecuteUpdateAsync(s=>s.SetProperty(x=>x.Status,"Expired"),ct);
        var due=db.HlsColdRestores.Where(x=>(x.Status=="Queued" || x.Status=="Restoring") &&
            x.NextCheckUtc<=now && (x.LeaseId==null || x.LeaseUntilUtc<=now));
        var id=await due.OrderBy(x=>x.NextCheckUtc).ThenBy(x=>x.Id).Select(x=>(Guid?)x.Id).FirstOrDefaultAsync(ct);
        if(id is null) return;
        var lease=Guid.NewGuid();
        if(await due.Where(x=>x.Id==id.Value).ExecuteUpdateAsync(s=>s.SetProperty(x=>x.LeaseId,(Guid?)lease)
            .SetProperty(x=>x.LeaseUntilUtc,(DateTimeOffset?)now.AddHours(2)),ct)!=1) return;
        var job=await db.HlsColdRestores.AsNoTracking().SingleAsync(x=>x.Id==id.Value && x.LeaseId==lease,ct);
        using var deadline=CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(TimeSpan.FromHours(1));
        try { await ProcessAsync(db,job,deadline.Token); }
        catch(Exception ex) when(!ct.IsCancellationRequested)
        {
            await Owned(db,job).ExecuteUpdateAsync(s=>s.SetProperty(x=>x.Attempts,x=>x.Attempts+1)
                .SetProperty(x=>x.Status,x=>x.Attempts>=4?"Failed":x.Status)
                .SetProperty(x=>x.Error,ex.GetType().Name)
                .SetProperty(x=>x.NextCheckUtc,DateTimeOffset.UtcNow.AddMinutes(15))
                .SetProperty(x=>x.LeaseId,(Guid?)null).SetProperty(x=>x.LeaseUntilUtc,(DateTimeOffset?)null),ct);
            // Deliberate redaction: provider/DB exceptions may include credentials or signed URLs.
#pragma warning disable S6667
            logger.LogWarning("HLS cold restore failed: {JobId} {ErrorType}",job.Id,ex.GetType().Name);
#pragma warning restore S6667
        }
    }
    private static IQueryable<HlsColdRestore> Owned(MediaAssetDbContext db,HlsColdRestore job)=>
        db.HlsColdRestores.Where(x=>x.Id==job.Id && x.LeaseId==job.LeaseId && x.LeaseUntilUtc>DateTimeOffset.UtcNow &&
            (x.Status=="Queued" || x.Status=="Restoring"));
    private async Task ProcessAsync(MediaAssetDbContext db,HlsColdRestore job,CancellationToken ct)
    {
        if(job.CreatedUtc<DateTimeOffset.UtcNow.AddDays(-7)) throw new InvalidDataException("Restore timed out.");
        var copy=await db.VariantReplicas.AsNoTracking().SingleOrDefaultAsync(x=>x.TenantId==job.TenantId &&
            x.Id==job.ReplicaId && x.AssetId==job.AssetId && x.VariantId==job.VariantId &&
            x.Purpose=="Archive" && x.Status=="Verified" && x.DestinationCode==job.LocationCode &&
            x.SizeBytes==job.SizeBytes && x.ObjectCount==job.ObjectCount,ct);
        if(copy is null || job.ObjectCount is <1 or >10000 || !string.Equals(job.ObjectPrefix, HlsReplicaWorker.Prefix(copy), StringComparison.Ordinal) ||
            !config.GetValue<bool>($"Storage:Locations:{job.LocationCode}:ColdRestoreEnabled") ||
            !await db.StorageLocations.AnyAsync(x=>x.Code==job.LocationCode && x.IsArchive && x.Enabled,ct) ||
            await db.ReplicaDisposals.AnyAsync(x=>x.TenantId==job.TenantId && x.Kind=="HLS" &&
                x.ReplicaId==job.ReplicaId && x.Status=="Held",ct))
            throw new InvalidDataException("Archive identity changed.");
        var variant=await db.Variants.AsNoTracking().SingleOrDefaultAsync(x=>x.TenantId==job.TenantId &&
            x.Id==job.VariantId && x.AssetId==job.AssetId && x.SizeBytes==job.SizeBytes && x.Format=="HLS",ct);
        if(variant is null) throw new InvalidDataException("Variant unavailable.");
        if(!await StorageRegionPolicy.AllowsAsync(db,job.TenantId,job.LocationCode,ct))
            throw new InvalidOperationException("Storage country not permitted.");
        var target=router.Resolve(job.LocationCode);
        var objects=await MediaVariantRelocationEndpoints.Inventory(target,job.ObjectPrefix,job.SizeBytes,job.ObjectCount,ct);
        if(objects is null || !objects.ContainsKey(variant.ManifestName)) throw new InvalidDataException("Archive inventory mismatch.");
        var (ready,earliest)=await ObserveObjectsAsync(db,job,target,objects,ct);
        // Metadata readiness only; the copy worker validates the playlist graph and bytes before delivery.
        var complete=ready==job.ObjectCount && (earliest is null || earliest>DateTimeOffset.UtcNow.AddHours(5));
        var availableUntil=complete?(earliest??DateTimeOffset.UtcNow.AddDays(job.Days)):(DateTimeOffset?)null;
        await Owned(db,job).ExecuteUpdateAsync(s=>s.SetProperty(x=>x.Status,complete?"Available":"Restoring")
            .SetProperty(x=>x.ReadyObjects,ready).SetProperty(x=>x.AvailableUntilUtc,availableUntil)
            .SetProperty(x=>x.NextCheckUtc,DateTimeOffset.UtcNow.AddMinutes(15))
            .SetProperty(x=>x.Attempts,0).SetProperty(x=>x.Error,(string?)null)
            .SetProperty(x=>x.LeaseId,(Guid?)null).SetProperty(x=>x.LeaseUntilUtc,(DateTimeOffset?)null),ct);
    }

    private async Task<(int Ready,DateTimeOffset? Earliest)> ObserveObjectsAsync(MediaAssetDbContext db,HlsColdRestore job,MediaStorageTarget target,Dictionary<string,long> objects,CancellationToken ct)
    {
        int ready=0,requested=0,checkedObjects=0;
        var requestLimit=Math.Clamp(config.GetValue("MediaMaintenance:HlsColdRestoreRequestsPerSweep",500),1,1000);
        DateTimeOffset? earliest=null;
        foreach(var item in objects.OrderBy(x=>x.Key,StringComparer.Ordinal))
        {
            ct.ThrowIfCancellationRequested();
            if(++checkedObjects%100==1 && !await Owned(db,job).AnyAsync(ct))
                throw new InvalidOperationException("Lease lost.");
            var key=job.ObjectPrefix+item.Key;
            var metadata=await target.Client.GetObjectMetadataAsync(new GetObjectMetadataRequest
                { BucketName=target.Options.Bucket,Key=key },ct);
            if(metadata.ContentLength!=item.Value) throw new InvalidDataException("Archive object size mismatch.");
            var storageClass=metadata.StorageClass?.Value;
            if(storageClass is not ("GLACIER" or "DEEP_ARCHIVE"))
            {
                if(storageClass is null or "STANDARD" or "STANDARD_IA" or "ONEZONE_IA" or "GLACIER_IR")
                { ready++; continue; }
                throw new InvalidDataException("Unsupported archive object class.");
            }
            if(metadata.RestoreInProgress==true) continue;
            if(metadata.RestoreExpiration is DateTime expires && expires.ToUniversalTime()>DateTime.UtcNow.AddHours(5))
            {
                var until=new DateTimeOffset(expires.ToUniversalTime());
                earliest=earliest is null || until<earliest.Value?until:earliest;
                ready++; continue;
            }
            if(requested>=requestLimit) continue;
            if(!await Owned(db,job).AnyAsync(ct)) throw new InvalidOperationException("Lease lost.");
            try
            {
                await target.Client.RestoreObjectAsync(new RestoreObjectRequest
                    { BucketName=target.Options.Bucket,Key=key,Days=job.Days,
                        Tier=string.Equals(job.Tier, "Bulk", StringComparison.Ordinal)?GlacierJobTier.Bulk:GlacierJobTier.Standard },ct);
            }
            catch(AmazonS3Exception ex) when(string.Equals(ex.ErrorCode, "RestoreAlreadyInProgress", StringComparison.Ordinal)) { /* An existing restore is sufficient; continue observing the object. */ }
            requested++;
        }
        return (ready,earliest);
    }
}
