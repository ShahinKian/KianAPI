using Amazon.S3;
using Amazon.S3.Model;
using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;
using System.Security.Cryptography;

namespace Kian.InternetRadio.Api.Platform.Infrastructure;

public sealed class HlsRelocationWorker(IServiceScopeFactory scopes,MediaStorageRouter router,IConfiguration config,
    ILogger<HlsRelocationWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer=new PeriodicTimer(TimeSpan.FromSeconds(15));
        do
        {
            if(config.GetValue<bool>("MediaMaintenance:HlsRelocationEnabled") &&
                config.GetValue<bool>("MediaMaintenance:HlsRelocationCopyEnabled"))
            {
                try { await SweepAsync(stoppingToken); }
                catch(OperationCanceledException) when(stoppingToken.IsCancellationRequested) { break; }
                // Deliberate redaction: provider/DB exceptions may include credentials or signed URLs.
#pragma warning disable S6667
                catch(Exception ex) { logger.LogWarning("HLS relocation sweep failed: {ErrorType}",ex.GetType().Name); }
#pragma warning restore S6667
            }
        } while(await timer.WaitForNextTickAsync(stoppingToken));
    }
    private async Task SweepAsync(CancellationToken ct)
    {
        await using var scope=scopes.CreateAsyncScope();
        var db=scope.ServiceProvider.GetRequiredService<MediaAssetDbContext>();
        var library=scope.ServiceProvider.GetRequiredService<LibraryDbContext>();
        var now=DateTimeOffset.UtcNow;
        await db.VariantRelocations.Where(x=>x.Status=="Pending" && x.AutoCopy && x.CopyAttempts>=3 &&
            x.CopyLeaseUntilUtc<=now && x.DestinationVerifiedUtc==null)
            .ExecuteUpdateAsync(s=>s.SetProperty(x=>x.CopyLeaseId,(Guid?)null)
                .SetProperty(x=>x.CopyLeaseUntilUtc,(DateTimeOffset?)null).SetProperty(x=>x.CopyError,"AttemptsExhausted"),ct);
        var eligible=db.VariantRelocations.Where(x=>x.Status=="Pending" && x.AutoCopy && x.CopyAttempts<3 &&
            x.DestinationVerifiedUtc==null && (x.CopyLeaseId==null || x.CopyLeaseUntilUtc<=now));
        var id=await eligible.OrderBy(x=>x.CreatedUtc).ThenBy(x=>x.Id).Select(x=>(Guid?)x.Id).FirstOrDefaultAsync(ct);
        if(id is null) return;
        var lease=Guid.NewGuid();
        if(await eligible.Where(x=>x.Id==id.Value).ExecuteUpdateAsync(s=>s.SetProperty(x=>x.CopyLeaseId,(Guid?)lease)
            .SetProperty(x=>x.CopyLeaseUntilUtc,(DateTimeOffset?)now.AddHours(5)).SetProperty(x=>x.CopyAttempts,x=>x.CopyAttempts+1),ct)!=1) return;
        var move=await db.VariantRelocations.AsNoTracking().SingleAsync(x=>x.Id==id.Value && x.CopyLeaseId==lease,ct);
        using var deadline=CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(TimeSpan.FromHours(4));
        try
        {
            await StageAsync(db,library,move,deadline.Token);
            var finished=DateTimeOffset.UtcNow;
            await db.VariantRelocations.Where(x=>x.Id==move.Id && x.Status=="Pending" && x.CopyLeaseId==lease && x.CopyLeaseUntilUtc>finished)
                .ExecuteUpdateAsync(s=>s.SetProperty(x=>x.DestinationVerifiedUtc,(DateTimeOffset?)finished)
                    .SetProperty(x=>x.CopyLeaseId,(Guid?)null).SetProperty(x=>x.CopyLeaseUntilUtc,(DateTimeOffset?)null)
                    .SetProperty(x=>x.CopyError,(string?)null),ct);
        }
        catch(Exception ex) when(!ct.IsCancellationRequested)
        {
            await db.VariantRelocations.Where(x=>x.Id==move.Id && x.CopyLeaseId==lease && x.Status=="Pending")
                .ExecuteUpdateAsync(s=>s.SetProperty(x=>x.CopyLeaseId,(Guid?)null)
                    .SetProperty(x=>x.CopyLeaseUntilUtc,(DateTimeOffset?)null).SetProperty(x=>x.CopyError,ex.GetType().Name),ct);
            // Deliberate redaction: provider/DB exceptions may include credentials or signed URLs.
#pragma warning disable S6667
            logger.LogWarning("HLS relocation failed: {MoveId} {ErrorType}",move.Id,ex.GetType().Name);
#pragma warning restore S6667
        }
    }
    private async Task StageAsync(MediaAssetDbContext db,LibraryDbContext library,MediaVariantRelocation move,CancellationToken ct)
    {
        var variant=await db.Variants.AsNoTracking().SingleOrDefaultAsync(x=>x.TenantId==move.TenantId &&
            x.Id==move.VariantId && x.AssetId==move.AssetId && x.StorageLocationCode==move.SourceCode &&
            x.ObjectPrefix==move.ObjectPrefix && x.SizeBytes==move.SizeBytes,ct);
        if(variant is null || !await MediaVariantRelocationEndpoints.Eligible(db,library,variant,ct) ||
            string.Equals(move.SourceCode, move.DestinationCode, StringComparison.Ordinal) || !await db.StorageLocations.AnyAsync(x=>x.Code==move.DestinationCode && x.Enabled,ct))
            throw new InvalidDataException("Relocation eligibility changed.");
        var copy=await db.VariantReplicas.AsNoTracking().SingleOrDefaultAsync(x=>x.TenantId==move.TenantId && x.Id==move.ReplicaId &&
            x.AssetId==move.AssetId && x.VariantId==move.VariantId && x.Status=="Verified" && x.DestinationCode==move.DestinationCode &&
            x.SizeBytes==move.SizeBytes && x.ObjectCount>0,ct);
        if(copy is null || await db.ReplicaDisposals.AnyAsync(x=>x.TenantId==move.TenantId && x.Kind=="HLS" &&
            x.ReplicaId==copy.Id && x.Status=="Held",ct)) throw new InvalidDataException("Replica unavailable.");
        if(!await StorageRegionPolicy.AllowsAsync(db,move.TenantId,move.SourceCode,ct) || !await StorageRegionPolicy.AllowsAsync(db,move.TenantId,move.DestinationCode,ct))
            throw new InvalidOperationException("Storage country not permitted.");
        var target=router.Resolve(move.DestinationCode);
        var prefix=HlsReplicaWorker.Prefix(copy);
        var objects=await MediaVariantRelocationEndpoints.Inventory(target,prefix,move.SizeBytes,copy.ObjectCount,ct);
        if(objects is null || !objects.ContainsKey(variant.ManifestName)) throw new InvalidDataException("Replica inventory invalid.");
        // Immutable canonical destination: never overwrite a mismatching existing object.
        foreach(var item in objects.OrderBy(x=>x.Key.EndsWith(".m3u8",StringComparison.Ordinal)))
        {
            if(!await db.VariantRelocations.AnyAsync(x=>x.Id==move.Id && x.Status=="Pending" && x.CopyLeaseId==move.CopyLeaseId &&
                x.CopyLeaseUntilUtc>DateTimeOffset.UtcNow,ct)) throw new InvalidOperationException("Lease lost.");
            byte[] hash;
            using(var source=await target.Client.GetObjectAsync(new GetObjectRequest{BucketName=target.Options.Bucket,Key=prefix+item.Key},ct))
            {
                if(source.ContentLength!=item.Value) throw new InvalidDataException("Replica object changed.");
                hash=await SHA256.HashDataAsync(source.ResponseStream,ct);
            }
            var key=move.ObjectPrefix+item.Key;
            try
            {
                using var existing=await target.Client.GetObjectAsync(new GetObjectRequest{BucketName=target.Options.Bucket,Key=key},ct);
                if(existing.ContentLength!=item.Value) throw new InvalidDataException("Destination conflict.");
                var existingHash=await SHA256.HashDataAsync(existing.ResponseStream,ct);
                if(!CryptographicOperations.FixedTimeEquals(hash,existingHash)) throw new InvalidDataException("Destination conflict.");
                continue;
            }
            catch(AmazonS3Exception ex) when(ex.StatusCode==System.Net.HttpStatusCode.NotFound) { /* Missing object is already deleted; cleanup is idempotent. */ }
            // Same-bucket copy; no full media download or staging disk required.
            await target.Client.CopyObjectAsync(new CopyObjectRequest
                { SourceBucket=target.Options.Bucket,SourceKey=prefix+item.Key,
                    DestinationBucket=target.Options.Bucket,DestinationKey=key },ct);
            using var destination=await target.Client.GetObjectAsync(new GetObjectRequest{BucketName=target.Options.Bucket,Key=key},ct);
            if(destination.ContentLength!=item.Value) throw new InvalidDataException("Destination size mismatch.");
            var destinationHash=await SHA256.HashDataAsync(destination.ResponseStream,ct);
            if(!CryptographicOperations.FixedTimeEquals(hash,destinationHash)) throw new InvalidDataException("Destination hash mismatch.");
        }
        if(!await MediaVariantRelocationEndpoints.EqualPrefixes(target,prefix,move.ObjectPrefix,move.SizeBytes,copy.ObjectCount,ct))
            throw new InvalidDataException("Destination inventory verification failed.");
    }
}
