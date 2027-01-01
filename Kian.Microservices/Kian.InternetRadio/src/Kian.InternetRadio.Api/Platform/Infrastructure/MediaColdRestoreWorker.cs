using Amazon.S3;
using Amazon.S3.Model;
using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;
using System.Security.Cryptography;

namespace Kian.InternetRadio.Api.Platform.Infrastructure;

public sealed class MediaColdRestoreWorker(IServiceScopeFactory scopes,MediaStorageRouter router,IConfiguration config,
    ILogger<MediaColdRestoreWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer=new PeriodicTimer(TimeSpan.FromMinutes(1));
        do
        {
            if(config.GetValue<bool>("MediaMaintenance:ColdRestoreEnabled"))
            {
                try { await SweepAsync(stoppingToken); }
                catch(OperationCanceledException) when(stoppingToken.IsCancellationRequested) { break; }
                // Deliberate redaction: provider/DB exceptions may include credentials or signed URLs.
#pragma warning disable S6667
                catch(Exception ex) { logger.LogWarning("Cold restore sweep failed: {ErrorType}",ex.GetType().Name); }
#pragma warning restore S6667
            }
        } while(await timer.WaitForNextTickAsync(stoppingToken));
    }
    private async Task SweepAsync(CancellationToken ct)
    {
        await using var scope=scopes.CreateAsyncScope();
        var db=scope.ServiceProvider.GetRequiredService<MediaAssetDbContext>();
        var now=DateTimeOffset.UtcNow;
        await db.ColdRestores.Where(x=>x.Status=="Available" && x.AvailableUntilUtc<=now)
            .ExecuteUpdateAsync(s=>s.SetProperty(x=>x.Status,"Expired"),ct);
        var due=db.ColdRestores.Where(x=>(x.Status=="Queued" || x.Status=="Restoring") &&
            x.NextCheckUtc<=now && (x.LeaseId==null || x.LeaseUntilUtc<=now));
        var id=await due.OrderBy(x=>x.NextCheckUtc).ThenBy(x=>x.Id).Select(x=>(Guid?)x.Id).FirstOrDefaultAsync(ct);
        if(id is null) return;
        var lease=Guid.NewGuid();
        if(await due.Where(x=>x.Id==id.Value).ExecuteUpdateAsync(s=>s.SetProperty(x=>x.LeaseId,(Guid?)lease)
            .SetProperty(x=>x.LeaseUntilUtc,(DateTimeOffset?)now.AddHours(2)),ct)!=1) return;
        var job=await db.ColdRestores.AsNoTracking().SingleAsync(x=>x.Id==id.Value && x.LeaseId==lease,ct);
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromHours(1));
        try
        {
            await ProcessAsync(db,job,timeout.Token);
        }
        catch(Exception ex) when(!ct.IsCancellationRequested)
        {
            await Owned(db,job).ExecuteUpdateAsync(s=>s.SetProperty(x=>x.Attempts,x=>x.Attempts+1)
                .SetProperty(x=>x.Status,x=>x.Attempts>=4?"Failed":x.Status)
                .SetProperty(x=>x.Error,ex.GetType().Name).SetProperty(x=>x.NextCheckUtc,DateTimeOffset.UtcNow.AddMinutes(15))
                .SetProperty(x=>x.LeaseId,(Guid?)null).SetProperty(x=>x.LeaseUntilUtc,(DateTimeOffset?)null),ct);
            // Deliberate redaction: provider/DB exceptions may include credentials or signed URLs.
#pragma warning disable S6667
            logger.LogWarning("Cold restore failed: {JobId} {ErrorType}",job.Id,ex.GetType().Name);
#pragma warning restore S6667
        }
    }
    private static IQueryable<MediaColdRestore> Owned(MediaAssetDbContext db,MediaColdRestore job)=>
        db.ColdRestores.Where(x=>x.Id==job.Id && x.LeaseId==job.LeaseId && x.LeaseUntilUtc>DateTimeOffset.UtcNow &&
            (x.Status=="Queued" || x.Status=="Restoring"));
    private async Task ProcessAsync(MediaAssetDbContext db,MediaColdRestore job,CancellationToken ct)
    {
        var copy=await db.Replicas.AsNoTracking().SingleOrDefaultAsync(x=>x.TenantId==job.TenantId &&
            x.AssetId==job.AssetId && x.Id==job.ReplicaId && x.Status=="Verified" && x.DestinationCode==job.LocationCode &&
            x.Sha256==job.Sha256 && x.SizeBytes==job.SizeBytes,ct);
        if(copy is null || !string.Equals(job.ObjectKey, MediaReplicaWorker.Key(copy), StringComparison.Ordinal) ||
            !config.GetValue<bool>($"Storage:Locations:{job.LocationCode}:ColdRestoreEnabled") ||
            !await db.StorageLocations.AnyAsync(x=>x.Code==job.LocationCode && x.IsArchive && x.Enabled,ct) ||
            await db.ReplicaDisposals.AnyAsync(x=>x.TenantId==job.TenantId && x.Kind=="Original" && x.ReplicaId==job.ReplicaId && x.Status=="Held",ct) ||
            !await db.Assets.AnyAsync(x=>x.TenantId==job.TenantId && x.Id==job.AssetId && x.Status=="Ready" &&
                x.SizeBytes==job.SizeBytes && x.Sha256==job.Sha256,ct))
            throw new InvalidDataException("Archive identity changed.");
        if(!await StorageRegionPolicy.AllowsAsync(db,job.TenantId,job.LocationCode,ct))
            throw new InvalidOperationException("Storage country not permitted.");
        var target=router.Resolve(job.LocationCode);
        var metadata=await target.Client.GetObjectMetadataAsync(new GetObjectMetadataRequest
            { BucketName=target.Options.Bucket,Key=job.ObjectKey },ct);
        if(metadata.ContentLength!=job.SizeBytes) throw new InvalidDataException("Archive size mismatch.");
        // S3 Glacier Flexible Retrieval and Deep Archive only.
        var storageClass=metadata.StorageClass?.Value;
        if(storageClass is not ("GLACIER" or "DEEP_ARCHIVE")) throw new InvalidDataException("Unsupported archive class.");
        var now=DateTimeOffset.UtcNow;
        if(job.CreatedUtc<now.AddDays(-7)) throw new InvalidDataException("Restore request timed out.");
        if(metadata.RestoreInProgress==true)
        {
            await PendingAsync(db,job,ct); return;
        }
        if(metadata.RestoreExpiration is DateTime expires && expires.ToUniversalTime()>now.UtcDateTime.AddMinutes(5))
        {
            using var obj=await target.Client.GetObjectAsync(new GetObjectRequest{BucketName=target.Options.Bucket,Key=job.ObjectKey},ct);
            if(obj.ContentLength!=job.SizeBytes) throw new InvalidDataException("Restored size mismatch.");
            var hash=Convert.ToHexString(await SHA256.HashDataAsync(obj.ResponseStream,ct));
            if(!string.Equals(hash,job.Sha256,StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("Restored checksum mismatch.");
            await Owned(db,job).ExecuteUpdateAsync(s=>s.SetProperty(x=>x.Status,"Available")
                .SetProperty(x=>x.AvailableUntilUtc,(DateTimeOffset?)new DateTimeOffset(expires.ToUniversalTime()))
                .SetProperty(x=>x.VerifiedUtc,(DateTimeOffset?)DateTimeOffset.UtcNow)
                .SetProperty(x=>x.Error,(string?)null).SetProperty(x=>x.LeaseId,(Guid?)null)
                .SetProperty(x=>x.LeaseUntilUtc,(DateTimeOffset?)null),ct);
            return;
        }
        if(!await Owned(db,job).AnyAsync(ct)) throw new InvalidOperationException("Lease lost.");
        try
        {
            await target.Client.RestoreObjectAsync(new RestoreObjectRequest
            { BucketName=target.Options.Bucket,Key=job.ObjectKey,Days=job.Days,
                Tier=string.Equals(job.Tier, "Bulk", StringComparison.Ordinal)?GlacierJobTier.Bulk:GlacierJobTier.Standard },ct);
        }
        catch(AmazonS3Exception ex) when(string.Equals(ex.ErrorCode, "RestoreAlreadyInProgress", StringComparison.Ordinal)) { /* An existing restore is sufficient; continue observing the object. */ }
        await PendingAsync(db,job,ct);
    }
    private static async Task PendingAsync(MediaAssetDbContext db,MediaColdRestore job,CancellationToken ct)
    {
        await Owned(db,job).ExecuteUpdateAsync(s=>s.SetProperty(x=>x.Status,"Restoring")
            .SetProperty(x=>x.NextCheckUtc,DateTimeOffset.UtcNow.AddMinutes(15))
            .SetProperty(x=>x.Attempts,0).SetProperty(x=>x.Error,(string?)null)
            .SetProperty(x=>x.LeaseId,(Guid?)null).SetProperty(x=>x.LeaseUntilUtc,(DateTimeOffset?)null),ct);
    }
}
