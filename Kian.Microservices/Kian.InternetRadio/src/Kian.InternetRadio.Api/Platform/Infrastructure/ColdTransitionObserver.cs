using Amazon.S3;
using Amazon.S3.Model;
using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Api.Platform.Infrastructure;

// Read-only observations of storage metadata; never changes lifecycle, tags or media.
public sealed class ColdTransitionObserver(IServiceScopeFactory scopes,MediaStorageRouter router,IConfiguration config,
    ILogger<ColdTransitionObserver> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer=new PeriodicTimer(TimeSpan.FromMinutes(1));
        do
        {
            if(config.GetValue<bool>("MediaMaintenance:ColdTransitionObservationEnabled"))
            {
                try { await SweepAsync(stoppingToken); }
                catch(OperationCanceledException) when(stoppingToken.IsCancellationRequested) { break; }
                // Deliberate redaction: provider/DB exceptions may include credentials or signed URLs.
#pragma warning disable S6667
                catch(Exception ex) { logger.LogWarning("Cold observation sweep failed: {ErrorType}",ex.GetType().Name); }
#pragma warning restore S6667
            }
        } while(await timer.WaitForNextTickAsync(stoppingToken));
    }
    private async Task SweepAsync(CancellationToken ct)
    {
        await using var scope=scopes.CreateAsyncScope();
        var db=scope.ServiceProvider.GetRequiredService<MediaAssetDbContext>();
        var now=DateTimeOffset.UtcNow;
        var due=db.ColdTransitions.Where(x=>x.Status=="Tagged" &&
            (x.NextObservationUtc==null || x.NextObservationUtc<=now) &&
            (x.LeaseId==null || x.LeaseUntilUtc<=now));
        var id=await due.OrderBy(x=>x.NextObservationUtc).ThenBy(x=>x.CreatedUtc).ThenBy(x=>x.Id)
            .Select(x=>(Guid?)x.Id).FirstOrDefaultAsync(ct);
        if(id is null) return;
        var lease=Guid.NewGuid();
        if(await due.Where(x=>x.Id==id.Value).ExecuteUpdateAsync(s=>s.SetProperty(x=>x.LeaseId,(Guid?)lease)
            .SetProperty(x=>x.LeaseUntilUtc,(DateTimeOffset?)now.AddHours(2)),ct)!=1) return;
        var job=await db.ColdTransitions.AsNoTracking().SingleAsync(x=>x.Id==id.Value && x.LeaseId==lease,ct);
        using var deadline=CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(TimeSpan.FromHours(1));
        try
        {
            var result=await ObserveAsync(db,job,deadline.Token);
            var observed=DateTimeOffset.UtcNow;
            var overdueDays=Math.Clamp(config.GetValue("MediaMaintenance:ColdTransitionOverdueDays",90),1,3650);
            var status=result.Status;
            if((string.Equals(status, "Pending", StringComparison.Ordinal) || string.Equals(status, "Partial", StringComparison.Ordinal)) && job.TaggedUtc<observed.AddDays(-overdueDays)) status="Overdue";
            var next=observed.AddHours(string.Equals(status, "Confirmed", StringComparison.Ordinal)?24:6);
            var confirmedUtc=string.Equals(status, "Confirmed", StringComparison.Ordinal)?(job.ColdConfirmedUtc??observed):(DateTimeOffset?)null;
            await Owned(db,job).ExecuteUpdateAsync(s=>s.SetProperty(x=>x.ObservationStatus,status)
                .SetProperty(x=>x.ColdObjects,result.Count).SetProperty(x=>x.LastObservedUtc,(DateTimeOffset?)observed)
                .SetProperty(x=>x.ColdConfirmedUtc,confirmedUtc)
                .SetProperty(x=>x.NextObservationUtc,(DateTimeOffset?)next).SetProperty(x=>x.ObservationError,result.Error)
                .SetProperty(x=>x.LeaseId,(Guid?)null).SetProperty(x=>x.LeaseUntilUtc,(DateTimeOffset?)null),ct);
        }
        catch(Exception ex) when(!ct.IsCancellationRequested)
        {
            await Owned(db,job).ExecuteUpdateAsync(s=>s.SetProperty(x=>x.ObservationStatus,"Error")
                .SetProperty(x=>x.ObservationError,ex.GetType().Name)
                .SetProperty(x=>x.LastObservedUtc,(DateTimeOffset?)DateTimeOffset.UtcNow)
                .SetProperty(x=>x.ColdConfirmedUtc,(DateTimeOffset?)null)
                .SetProperty(x=>x.NextObservationUtc,(DateTimeOffset?)DateTimeOffset.UtcNow.AddHours(1))
                .SetProperty(x=>x.LeaseId,(Guid?)null).SetProperty(x=>x.LeaseUntilUtc,(DateTimeOffset?)null),ct);
            // Deliberate redaction: provider/DB exceptions may include credentials or signed URLs.
#pragma warning disable S6667
            logger.LogWarning("Cold observation failed: {JobId} {ErrorType}",job.Id,ex.GetType().Name);
#pragma warning restore S6667
        }
    }
    private static IQueryable<MediaColdTransition> Owned(MediaAssetDbContext db,MediaColdTransition job)=>
        db.ColdTransitions.Where(x=>x.Id==job.Id && x.Status=="Tagged" && x.LeaseId==job.LeaseId &&
            x.LeaseUntilUtc>DateTimeOffset.UtcNow);
    private sealed record Observation(string Status,int Count,string? Error=null);
    private async Task<Observation> ObserveAsync(MediaAssetDbContext db,MediaColdTransition job,CancellationToken ct)
    {
        if(job.StorageClass is not ("GLACIER" or "DEEP_ARCHIVE") || job.ObjectCount is <1 or >10000 ||
            !router.Contains(job.LocationCode) ||
            !await db.StorageLocations.AnyAsync(x=>x.Code==job.LocationCode && x.IsArchive && x.Enabled,ct))
            return new("Mismatch",0,"ArchiveConfigurationChanged");
        if(await db.ReplicaDisposals.AnyAsync(x=>x.TenantId==job.TenantId && x.Kind==job.Kind &&
            x.ReplicaId==job.ReplicaId && x.Status=="Held",ct)) return new("Pending",0,"DisposalHeld");
        var target=router.Resolve(job.LocationCode);
        Dictionary<string,long>? objects;
        if(string.Equals(job.Kind, "Original", StringComparison.Ordinal))
        {
            var copy=await db.Replicas.AsNoTracking().SingleOrDefaultAsync(x=>x.TenantId==job.TenantId &&
                x.AssetId==job.AssetId && x.Id==job.ReplicaId && x.Status=="Verified" && x.DestinationCode==job.LocationCode,ct);
            if(copy is null) return new("Missing",0,"ReplicaNotRegistered");
            if(job.ObjectCount!=1 || copy.SizeBytes<=0) return new("Mismatch",0,"ReplicaIdentityChanged");
            objects=new(StringComparer.Ordinal){{MediaReplicaWorker.Key(copy),copy.SizeBytes}};
        }
        else if(string.Equals(job.Kind, "HLS", StringComparison.Ordinal))
        {
            var copy=await db.VariantReplicas.AsNoTracking().SingleOrDefaultAsync(x=>x.TenantId==job.TenantId &&
                x.AssetId==job.AssetId && x.Id==job.ReplicaId && x.Status=="Verified" && x.Purpose=="Archive" &&
                x.DestinationCode==job.LocationCode,ct);
            if(copy is null) return new("Missing",0,"ReplicaNotRegistered");
            if(copy.ObjectCount!=job.ObjectCount || copy.SizeBytes<=0) return new("Mismatch",0,"ReplicaIdentityChanged");
            var prefix=HlsReplicaWorker.Prefix(copy);
            var inventory=await MediaVariantRelocationEndpoints.Inventory(target,prefix,copy.SizeBytes,copy.ObjectCount,ct);
            if(inventory is null) return new("Mismatch",0,"InventoryMismatch");
            objects=inventory.ToDictionary(x=>prefix+x.Key,x=>x.Value,StringComparer.Ordinal);
        }
        else return new("Mismatch",0,"InvalidKind");
        return await ObserveObjectsAsync(db,job,target,objects,ct);
    }

    private static async Task<Observation> ObserveObjectsAsync(MediaAssetDbContext db,MediaColdTransition job,MediaStorageTarget target,Dictionary<string,long> objects,CancellationToken ct)
    {
        int count=0,checkedObjects=0;
        foreach(var item in objects.OrderBy(x=>x.Key,StringComparer.Ordinal))
        {
            ct.ThrowIfCancellationRequested();
            if(++checkedObjects%100==1 && !await Owned(db,job).AnyAsync(ct))
                throw new InvalidOperationException("Observation lease lost.");
            try
            {
                var metadata=await target.Client.GetObjectMetadataAsync(new GetObjectMetadataRequest
                    { BucketName=target.Options.Bucket,Key=item.Key },ct);
                if(metadata.ContentLength!=item.Value) return new("Mismatch",count,"ObjectSizeMismatch");
                var storageClass=metadata.StorageClass?.Value;
                if(string.Equals(storageClass, job.StorageClass, StringComparison.Ordinal)) count++;
                else if(storageClass is "GLACIER" or "DEEP_ARCHIVE") return new("Mismatch",count,"UnexpectedColdClass");
            }
            catch(AmazonS3Exception ex) when(ex.StatusCode==System.Net.HttpStatusCode.NotFound)
            { return new("Missing",count,"ObjectNotFound"); }
        }
        var state=count==0?"Pending":"Partial";
        if(count==job.ObjectCount)state="Confirmed";
        return new(state,count);
    }
}
