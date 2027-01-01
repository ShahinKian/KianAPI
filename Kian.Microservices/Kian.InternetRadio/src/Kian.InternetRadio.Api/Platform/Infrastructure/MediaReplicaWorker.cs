using Amazon.S3;
using Amazon.S3.Model;
using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;
using System.Security.Cryptography;

namespace Kian.InternetRadio.Api.Platform.Infrastructure;

public sealed class MediaReplicaWorker(IServiceScopeFactory scopes,MediaStorageRouter router,IConfiguration config,
    ILogger<MediaReplicaWorker> logger) : BackgroundService
{
    private static readonly TimeSpan JobLimit=TimeSpan.FromHours(4);
    // A longer lease prevents another worker from overwriting an in-flight destination.
    private static readonly TimeSpan LeaseLimit=TimeSpan.FromHours(5);
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer=new PeriodicTimer(TimeSpan.FromSeconds(15));
        do
        {
            try { await SweepAsync(stoppingToken); }
            catch(OperationCanceledException) when(stoppingToken.IsCancellationRequested) { break; }
            // Deliberate redaction: provider/DB exceptions may include credentials or signed URLs.
#pragma warning disable S6667
            catch(Exception ex) { logger.LogWarning("Replica sweep failed: {ErrorType}",ex.GetType().Name); }
#pragma warning restore S6667
        } while(await timer.WaitForNextTickAsync(stoppingToken));
    }
    private async Task SweepAsync(CancellationToken ct)
    {
        await using var scope=scopes.CreateAsyncScope();
        var db=scope.ServiceProvider.GetRequiredService<MediaAssetDbContext>();
        var now=DateTimeOffset.UtcNow;
        await db.Replicas.Where(x=>x.Status=="Copying" && x.LeaseUntilUtc<=now && x.Attempts>=3)
            .ExecuteUpdateAsync(s=>s.SetProperty(x=>x.Status,"Failed").SetProperty(x=>x.Error,"AttemptsExhausted")
                .SetProperty(x=>x.LeaseId,(Guid?)null).SetProperty(x=>x.LeaseUntilUtc,(DateTimeOffset?)null),ct);
        var id=await db.Replicas.AsNoTracking().Where(x=>x.Attempts<3 && !db.ReplicaDisposals.Any(d=>d.TenantId==x.TenantId && d.Kind=="Original" && d.ReplicaId==x.Id && d.Status=="Held") && (x.Status=="Queued" ||
            (x.Status=="Copying" && x.LeaseUntilUtc<=now))).OrderBy(x=>x.CreatedUtc).ThenBy(x=>x.Id)
            .Select(x=>(Guid?)x.Id).FirstOrDefaultAsync(ct);
        if(id is null) return;
        var lease=Guid.NewGuid();
        var claimed=await db.Replicas.Where(x=>x.Id==id.Value && x.Attempts<3 && (x.Status=="Queued" ||
            (x.Status=="Copying" && x.LeaseUntilUtc<=now)))
            .ExecuteUpdateAsync(s=>s.SetProperty(x=>x.Status,"Copying").SetProperty(x=>x.LeaseId,(Guid?)lease)
                .SetProperty(x=>x.LeaseUntilUtc,(DateTimeOffset?)now.Add(LeaseLimit)).SetProperty(x=>x.Attempts,x=>x.Attempts+1),ct);
        if(claimed!=1) return;
        var row=await db.Replicas.AsNoTracking().SingleAsync(x=>x.Id==id.Value && x.LeaseId==lease,ct);
        using var deadline=CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(JobLimit);
        try
        {
            await CopyAsync(db,row,deadline.Token);
            var finished=DateTimeOffset.UtcNow;
            await db.Replicas.Where(x=>x.Id==row.Id && x.LeaseId==lease && x.Status=="Copying" && x.LeaseUntilUtc>finished)
                .ExecuteUpdateAsync(s=>s.SetProperty(x=>x.Status,"Verified").SetProperty(x=>x.VerifiedUtc,(DateTimeOffset?)finished)
                    .SetProperty(x=>x.LeaseId,(Guid?)null).SetProperty(x=>x.LeaseUntilUtc,(DateTimeOffset?)null)
                    .SetProperty(x=>x.Error,(string?)null).SetProperty(x=>x.MultipartUploadId,(string?)null),ct);
        }
        catch(Exception ex) when(!ct.IsCancellationRequested)
        {
            var error=ex.GetType().Name;
            await db.Replicas.Where(x=>x.Id==row.Id && x.LeaseId==lease && x.Status=="Copying")
                .ExecuteUpdateAsync(s=>s.SetProperty(x=>x.Status,x=>x.Attempts>=3?"Failed":"Queued")
                    .SetProperty(x=>x.Error,error).SetProperty(x=>x.LeaseId,(Guid?)null)
                    .SetProperty(x=>x.LeaseUntilUtc,(DateTimeOffset?)null),ct);
            // Deliberate redaction: provider/DB exceptions may include credentials or signed URLs.
#pragma warning disable S6667
            logger.LogWarning("Replica copy failed: {ReplicaId} {ErrorType}",row.Id,error);
#pragma warning restore S6667
        }
    }

    private async Task CopyAsync(MediaAssetDbContext db,MediaReplica row,CancellationToken ct)
    {
        var asset=await db.Assets.AsNoTracking().SingleOrDefaultAsync(x=>x.Id==row.AssetId && x.TenantId==row.TenantId,ct);
        if(asset is null || !string.Equals(asset.Status, "Ready", StringComparison.Ordinal) || (row.ColdRestoreId==null && !string.Equals(asset.StorageLocationCode, row.SourceCode, StringComparison.Ordinal)) ||
            asset.SizeBytes!=row.SizeBytes || !string.Equals(asset.Sha256, row.Sha256, StringComparison.Ordinal) || row.SizeBytes<=0 ||
            row.SizeBytes>MediaReplicaEndpoints.MaxCopyBytes || string.Equals(row.SourceCode, row.DestinationCode, StringComparison.Ordinal))
            throw new InvalidDataException("Replica source changed.");
        var key=MultipartMediaStore.Key(row.TenantId,row.AssetId);
        if(!string.Equals(asset.StorageKey, key, StringComparison.Ordinal)) throw new InvalidDataException("Invalid source key.");
        key=await ResolveSourceKeyAsync(db,row,key,ct);
        if(!await StorageRegionPolicy.AllowsAsync(db,row.TenantId,row.SourceCode,ct) || !await StorageRegionPolicy.AllowsAsync(db,row.TenantId,row.DestinationCode,ct))
            throw new InvalidOperationException("Storage country not permitted.");
        var source=router.Resolve(row.SourceCode);
        var destination=router.Resolve(row.DestinationCode);
        if(row.ColdRestoreId!=null)
        {
            var metadata=await source.Client.GetObjectMetadataAsync(new GetObjectMetadataRequest{BucketName=source.Options.Bucket,Key=key},ct);
            if(metadata.ContentLength!=row.SizeBytes || metadata.RestoreInProgress==true ||
                metadata.RestoreExpiration is not DateTime expiry || expiry.ToUniversalTime()<=DateTime.UtcNow.AddHours(4))
                throw new InvalidDataException("Provider restore access insufficient.");
        }
        // Replica objects use a dedicated immutable key. Never overwrite an original.
        var replicaKey=Key(row);
        if(await VerifyAsync(destination,replicaKey,row,ct)) return;
        var directory=Path.GetFullPath(config["MediaWorker:InputDirectory"]??Path.GetTempPath());
        Directory.CreateDirectory(directory);
        if(new DriveInfo(Path.GetPathRoot(directory)!).AvailableFreeSpace<row.SizeBytes+512L*1024*1024)
            throw new IOException("Insufficient replica workspace.");
        var file=Path.Combine(directory,"replica-"+Guid.NewGuid().ToString("N"));
        try
        {
            using(var response=await source.Client.GetObjectAsync(new GetObjectRequest{BucketName=source.Options.Bucket,Key=key},ct))
            {
                if(response.ContentLength!=row.SizeBytes) throw new InvalidDataException("Source length mismatch.");
                await using var output=new FileStream(file,FileMode.CreateNew,FileAccess.Write,FileShare.None);
                await response.ResponseStream.CopyToAsync(output,ct);
            }
            await using(var stream=File.OpenRead(file))
            {
                if(stream.Length!=row.SizeBytes || !string.Equals(Convert.ToHexString(await SHA256.HashDataAsync(stream,ct)),row.Sha256,StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("Source checksum mismatch.");
                stream.Position=0;
                await ReplicaMultipartTransfer.UploadAsync(db,row,destination,replicaKey,asset.ContentType,stream,ct);
            }
            if(!await VerifyAsync(destination,replicaKey,row,ct)) throw new InvalidDataException("Destination verification failed.");
        }
        finally { File.Delete(file); }
    }

    public static string Key(MediaReplica row)=>$"tenants/{row.TenantId:D}/replicas/{row.AssetId:D}/{row.Id:D}/original";
    private static async Task<bool> VerifyAsync(MediaStorageTarget target,string key,MediaReplica row,CancellationToken ct)
    {
        try
        {
            using var response=await target.Client.GetObjectAsync(new GetObjectRequest{BucketName=target.Options.Bucket,Key=key},ct);
            return response.ContentLength==row.SizeBytes &&
                string.Equals(Convert.ToHexString(await SHA256.HashDataAsync(response.ResponseStream,ct)),row.Sha256,StringComparison.OrdinalIgnoreCase);
        }
        catch(AmazonS3Exception ex) when(ex.StatusCode==System.Net.HttpStatusCode.NotFound) { return false; }
    }

    private async Task<string> ResolveSourceKeyAsync(MediaAssetDbContext db,MediaReplica row,string key,CancellationToken ct)
    {
        if(row.ColdRestoreId is Guid restoreId)
        {
            if(!config.GetValue<bool>("MediaMaintenance:ColdRestoreEnabled") || !config.GetValue<bool>("MediaMaintenance:ColdRestoreCopyEnabled"))
                throw new InvalidOperationException("Cold restore copying disabled.");
            var job=await db.ColdRestores.AsNoTracking().SingleOrDefaultAsync(x=>x.TenantId==row.TenantId &&
                x.Id==restoreId && x.AssetId==row.AssetId && x.LocationCode==row.SourceCode && x.Status=="Available" &&
                x.VerifiedUtc!=null && x.AvailableUntilUtc>DateTimeOffset.UtcNow.AddHours(4) &&
                x.SizeBytes==row.SizeBytes && x.Sha256==row.Sha256,ct);
            if(job is null) throw new InvalidDataException("Restore access expired or insufficient.");
            var archived=await db.Replicas.AsNoTracking().SingleOrDefaultAsync(x=>x.TenantId==row.TenantId &&
                x.Id==job.ReplicaId && x.AssetId==row.AssetId && x.Status=="Verified" && x.DestinationCode==row.SourceCode &&
                x.Sha256==row.Sha256 && x.SizeBytes==row.SizeBytes,ct);
            if(archived is null || !string.Equals(job.ObjectKey, Key(archived), StringComparison.Ordinal) ||
                await db.ReplicaDisposals.AnyAsync(x=>x.TenantId==row.TenantId && x.Kind=="Original" &&
                    x.ReplicaId==archived.Id && x.Status=="Held",ct) ||
                !await db.StorageLocations.AnyAsync(x=>x.Code==row.DestinationCode && x.Enabled && !x.IsArchive,ct))
                throw new InvalidDataException("Restore source or target changed.");
            key=job.ObjectKey;
        }
        return key;
    }
}
