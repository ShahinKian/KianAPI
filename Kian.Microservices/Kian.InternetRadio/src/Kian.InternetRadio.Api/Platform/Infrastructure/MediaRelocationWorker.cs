using Amazon.S3;
using Amazon.S3.Model;
using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;
using System.Security.Cryptography;

namespace Kian.InternetRadio.Api.Platform.Infrastructure;

public sealed class MediaRelocationWorker(IServiceScopeFactory scopes,MediaStorageRouter router,IConfiguration config,ILogger<MediaRelocationWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer=new PeriodicTimer(TimeSpan.FromSeconds(15));
        do
        {
            try { await SweepAsync(stoppingToken); }
            catch(OperationCanceledException) when(stoppingToken.IsCancellationRequested) { break; }
            // Deliberate redaction: provider/DB exceptions may include credentials or signed URLs.
#pragma warning disable S6667
            catch(Exception ex) { logger.LogWarning("Relocation sweep failed: {ErrorType}",ex.GetType().Name); }
#pragma warning restore S6667
        } while(await timer.WaitForNextTickAsync(stoppingToken));
    }
    private async Task SweepAsync(CancellationToken ct)
    {
        await using var scope=scopes.CreateAsyncScope();
        var db=scope.ServiceProvider.GetRequiredService<MediaAssetDbContext>();
        var now=DateTimeOffset.UtcNow;
        await db.Relocations.Where(x=>x.Status=="PendingVerification" && x.AutoCopy && x.CopyAttempts>=3 &&
            x.CopyLeaseUntilUtc<=now && x.DestinationVerifiedUtc==null)
            .ExecuteUpdateAsync(s=>s.SetProperty(x=>x.CopyLeaseId,(Guid?)null)
                .SetProperty(x=>x.CopyLeaseUntilUtc,(DateTimeOffset?)null).SetProperty(x=>x.CopyError,"AttemptsExhausted"),ct);
        var eligible=db.Relocations.Where(x=>x.Status=="PendingVerification" && x.AutoCopy && x.CopyAttempts<3 &&
            x.DestinationVerifiedUtc==null && (x.CopyLeaseId==null || x.CopyLeaseUntilUtc<=now));
        var id=await eligible.OrderBy(x=>x.CreatedUtc).ThenBy(x=>x.Id).Select(x=>(Guid?)x.Id).FirstOrDefaultAsync(ct);
        if(id is null) return;
        var lease=Guid.NewGuid();
        if(await eligible.Where(x=>x.Id==id.Value).ExecuteUpdateAsync(s=>s.SetProperty(x=>x.CopyLeaseId,(Guid?)lease)
            .SetProperty(x=>x.CopyLeaseUntilUtc,(DateTimeOffset?)now.AddHours(5)).SetProperty(x=>x.CopyAttempts,x=>x.CopyAttempts+1),ct)!=1) return;
        var move=await db.Relocations.AsNoTracking().SingleAsync(x=>x.Id==id.Value && x.CopyLeaseId==lease,ct);
        using var deadline=CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(TimeSpan.FromHours(4));
        try
        {
            await CopyAsync(db,move,deadline.Token);
            var finished=DateTimeOffset.UtcNow;
            await db.Relocations.Where(x=>x.Id==move.Id && x.Status=="PendingVerification" && x.CopyLeaseId==lease && x.CopyLeaseUntilUtc>finished)
                .ExecuteUpdateAsync(s=>s.SetProperty(x=>x.DestinationVerifiedUtc,(DateTimeOffset?)finished)
                    .SetProperty(x=>x.CopyLeaseId,(Guid?)null).SetProperty(x=>x.CopyLeaseUntilUtc,(DateTimeOffset?)null)
                    .SetProperty(x=>x.CopyError,(string?)null),ct);
        }
        catch(Exception ex) when(!ct.IsCancellationRequested)
        {
            await db.Relocations.Where(x=>x.Id==move.Id && x.CopyLeaseId==lease && x.Status=="PendingVerification")
                .ExecuteUpdateAsync(s=>s.SetProperty(x=>x.CopyLeaseId,(Guid?)null)
                    .SetProperty(x=>x.CopyLeaseUntilUtc,(DateTimeOffset?)null).SetProperty(x=>x.CopyError,ex.GetType().Name),ct);
            // Deliberate redaction: provider/DB exceptions may include credentials or signed URLs.
#pragma warning disable S6667
            logger.LogWarning("Relocation failed: {MoveId} {ErrorType}",move.Id,ex.GetType().Name);
#pragma warning restore S6667
        }
    }
    private async Task CopyAsync(MediaAssetDbContext db,MediaRelocation move,CancellationToken ct)
    {
        var key=MultipartMediaStore.Key(move.TenantId,move.AssetId);
        var asset=await db.Assets.AsNoTracking().SingleOrDefaultAsync(x=>x.TenantId==move.TenantId && x.Id==move.AssetId &&
            x.Status=="Ready" && x.StorageLocationCode==move.SourceCode && x.Sha256==move.Sha256 && x.SizeBytes==move.SizeBytes &&
            !x.ReprocessRequested && x.ProcessingLeaseId==null,ct);
        if(asset is null || !string.Equals(asset.StorageKey, key, StringComparison.Ordinal) || string.Equals(move.SourceCode, move.DestinationCode, StringComparison.Ordinal) || move.SizeBytes<=0 ||
            move.SizeBytes>20L*1024*1024*1024) throw new InvalidDataException("Relocation source changed.");
        if(!await StorageRegionPolicy.AllowsAsync(db,move.TenantId,move.SourceCode,ct) || !await StorageRegionPolicy.AllowsAsync(db,move.TenantId,move.DestinationCode,ct))
            throw new InvalidOperationException("Storage country not permitted.");
        var source=router.Resolve(move.SourceCode);
        var target=router.Resolve(move.DestinationCode);
        var sourceKey=key;
        if(move.RecoveryReplicaId is Guid replicaId)
        {
            if(!config.GetValue<bool>("MediaMaintenance:ReplicaRecoveryEnabled"))
                throw new InvalidOperationException("Replica recovery disabled.");
            var copy=await db.Replicas.AsNoTracking().SingleOrDefaultAsync(x=>x.TenantId==move.TenantId &&
                x.Id==replicaId && x.AssetId==move.AssetId && x.Status=="Verified" && x.LeaseId==null &&
                x.DestinationCode==move.DestinationCode && x.Sha256==move.Sha256 && x.SizeBytes==move.SizeBytes,ct);
            if(copy is null || !await db.StorageLocations.AnyAsync(x=>x.Code==move.DestinationCode && x.Enabled && !x.IsArchive,ct) ||
                await db.ReplicaDisposals.AnyAsync(x=>x.TenantId==move.TenantId && x.Kind=="Original" &&
                    x.ReplicaId==replicaId && x.Status=="Held",ct)) throw new InvalidDataException("Recovery replica unavailable.");
            source=target; sourceKey=MediaReplicaWorker.Key(copy);
        }
        if(await DestinationExistsAsync(target,key,move,ct))return;
        await TransferAsync(db,move,source,sourceKey,target,key,asset.ContentType,ct);
        using var verified=await target.Client.GetObjectAsync(new GetObjectRequest{BucketName=target.Options.Bucket,Key=key},ct);
        if(verified.ContentLength!=move.SizeBytes || !string.Equals(Convert.ToHexString(await SHA256.HashDataAsync(verified.ResponseStream,ct)),move.Sha256,StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Destination checksum mismatch.");
    }

    private static async Task<bool> DestinationExistsAsync(MediaStorageTarget target,string key,MediaRelocation move,CancellationToken ct)
    {
        // Existing destination must match exactly; never replace a conflicting object.
        try
        {
            using var existing=await target.Client.GetObjectAsync(new GetObjectRequest{BucketName=target.Options.Bucket,Key=key},ct);
            if(existing.ContentLength!=move.SizeBytes || !string.Equals(Convert.ToHexString(await SHA256.HashDataAsync(existing.ResponseStream,ct)),move.Sha256,StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Destination conflict.");
            return true;
        }
        catch(AmazonS3Exception ex) when(ex.StatusCode==System.Net.HttpStatusCode.NotFound) { /* Missing object is already deleted; cleanup is idempotent. */ }
        return false;
    }

    private async Task TransferAsync(MediaAssetDbContext db,MediaRelocation move,MediaStorageTarget source,string sourceKey,MediaStorageTarget target,string key,string contentType,CancellationToken ct)
    {
        using var original=await source.Client.GetObjectAsync(new GetObjectRequest{BucketName=source.Options.Bucket,Key=sourceKey},ct);
        if(original.ContentLength!=move.SizeBytes) throw new InvalidDataException("Source size mismatch.");
        var upload=await target.Client.InitiateMultipartUploadAsync(new InitiateMultipartUploadRequest
            { BucketName=target.Options.Bucket,Key=key,ContentType=contentType },ct);
        var parts=new List<PartETag>();
        using var hash=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer=new byte[32*1024*1024];
        var remaining=move.SizeBytes;
        try
        {
            while(remaining>0)
            {
                if(!await db.Relocations.AnyAsync(x=>x.Id==move.Id && x.Status=="PendingVerification" && x.CopyLeaseId==move.CopyLeaseId &&
                    x.CopyLeaseUntilUtc>DateTimeOffset.UtcNow,ct)) throw new InvalidOperationException("Lease lost.");
                var size=(int)Math.Min(buffer.Length,remaining);
                await original.ResponseStream.ReadExactlyAsync(buffer.AsMemory(0,size),ct);
                hash.AppendData(buffer,0,size);
                using var body=new MemoryStream(buffer,0,size,writable:false);
                var number=parts.Count+1;
                var result=await target.Client.UploadPartAsync(new UploadPartRequest
                { BucketName=target.Options.Bucket,Key=key,UploadId=upload.UploadId,PartNumber=number,PartSize=size,InputStream=body },ct);
                parts.Add(new PartETag(number,result.ETag)); remaining-=size;
            }
            if(await original.ResponseStream.ReadAsync(new byte[1].AsMemory(),ct)!=0 ||
                !string.Equals(Convert.ToHexString(hash.GetHashAndReset()),move.Sha256,StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Source checksum mismatch.");
            if(!await db.Relocations.AnyAsync(x=>x.Id==move.Id && x.Status=="PendingVerification" && x.CopyLeaseId==move.CopyLeaseId &&
                x.CopyLeaseUntilUtc>DateTimeOffset.UtcNow,ct)) throw new InvalidOperationException("Lease lost.");
            await target.Client.CompleteMultipartUploadAsync(new CompleteMultipartUploadRequest
                { BucketName=target.Options.Bucket,Key=key,UploadId=upload.UploadId,PartETags=parts },ct);
        }
        catch
        {
            using var cleanup=new CancellationTokenSource(TimeSpan.FromSeconds(15));
            try { await target.Client.AbortMultipartUploadAsync(new AbortMultipartUploadRequest
                { BucketName=target.Options.Bucket,Key=key,UploadId=upload.UploadId },cleanup.Token); }
            // Deliberate redaction: provider/DB exceptions may include credentials or signed URLs.
#pragma warning disable S6667
            catch(Exception ex) { logger.LogWarning("Relocation multipart cleanup failed: {ErrorType}",ex.GetType().Name); }
#pragma warning restore S6667
            throw;
        }
    }
}
