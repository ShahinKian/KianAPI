using System.Security.Claims;
using System.Security.Cryptography;
using Amazon.S3;
using Amazon.S3.Model;
using Kian.InternetRadio.Api.Platform.Infrastructure;
using Kian.InternetRadio.Api.Tenancy;
using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Api.Platform;

// This partial declaration keeps irreversible disposal operations separate from endpoint routing.
#pragma warning disable MA0048
public static partial class MediaReplicaDisposalEndpoints
#pragma warning restore MA0048
{
    private static async Task<bool> PrimaryExistsAsync(MediaAssetDbContext db,MediaStorageRouter router,MediaReplicaDisposal hold,CancellationToken ct)
    {
        var asset=await db.Assets.AsNoTracking().SingleAsync(x=>x.TenantId==hold.TenantId && x.Id==hold.AssetId,ct);
        if(string.Equals(hold.Kind, "Original", StringComparison.Ordinal))
        {
            if(!string.Equals(asset.StorageKey, MultipartMediaStore.Key(asset.TenantId,asset.Id), StringComparison.Ordinal) || asset.Sha256 is not {Length:64}) return false;
            var target=router.Resolve(asset.StorageLocationCode);
            using var response=await target.Client.GetObjectAsync(new GetObjectRequest{BucketName=target.Options.Bucket,Key=asset.StorageKey},ct);
            return response.ContentLength==asset.SizeBytes &&
                string.Equals(Convert.ToHexString(await SHA256.HashDataAsync(response.ResponseStream,ct)),asset.Sha256,StringComparison.OrdinalIgnoreCase);
        }
        var copy=await db.VariantReplicas.AsNoTracking().SingleAsync(x=>x.TenantId==hold.TenantId && x.Id==hold.ReplicaId,ct);
        var variant=await db.Variants.AsNoTracking().SingleAsync(x=>x.TenantId==hold.TenantId && x.Id==copy.VariantId,ct);
        if(!string.Equals(variant.ObjectPrefix, $"tenants/{hold.TenantId:D}/assets/{hold.AssetId:D}/hls/{variant.Id:D}/", StringComparison.Ordinal) ||
            variant.ManifestName is not ("master.m3u8" or "index.m3u8")) return false;
        var source=router.Resolve(variant.StorageLocationCode);
        // Verify the exact primary manifest and aggregate object size. This is not
        // a complete cryptographic audit of the primary HLS graph.
        var metadata=await source.Client.GetObjectMetadataAsync(new GetObjectMetadataRequest
            { BucketName=source.Options.Bucket,Key=variant.ObjectPrefix+variant.ManifestName },ct);
        if(metadata.ContentLength is <=0 or >1048576) return false;
        var request=new ListObjectsV2Request{BucketName=source.Options.Bucket,Prefix=variant.ObjectPrefix,MaxKeys=1000};
        long total=0; var count=0;
        while(true)
        {
            var page=await source.Client.ListObjectsV2Async(request,ct);
            foreach(var item in page.S3Objects??[])
            {
                if(!item.Key.StartsWith(variant.ObjectPrefix,StringComparison.Ordinal) || !AllowedHlsName(item.Key[variant.ObjectPrefix.Length..])) return false;
                total=checked(total+item.Size.GetValueOrDefault()); count++;
                if(total>variant.SizeBytes || count>250000) return false;
            }
            if(page.IsTruncated!=true) return count>0 && total==variant.SizeBytes;
            if(string.IsNullOrEmpty(page.NextContinuationToken) || string.Equals(page.NextContinuationToken, request.ContinuationToken, StringComparison.Ordinal)) return false;
            request.ContinuationToken=page.NextContinuationToken;
        }
    }
    private static bool AllowedHlsName(string name)=>System.Text.RegularExpressions.Regex.IsMatch(name,
        @"^(master\.m3u8|((v[0-9]{1,4}|[as][0-7])/)?(index\.m3u8|seg[0-9]{6}\.(ts|vtt)))$", System.Text.RegularExpressions.RegexOptions.ExplicitCapture, TimeSpan.FromSeconds(1));

    private static async Task<IResult> DeleteObjects(Guid tenant,Guid id,Request input,MediaAssetDbContext db,LibraryDbContext library,
        MediaStorageRouter router,TenantAccess access,ClaimsPrincipal user,IConfiguration config,CancellationToken ct)
    {
        if(!await Allowed(access,user,tenant,ct)) return Results.NotFound();
        return await DeleteBatchAsync(tenant,id,input,db,library,router,config,false,ct);
    }
    internal static async Task<IResult> DeleteBatchAsync(Guid tenant,Guid id,Request input,MediaAssetDbContext db,
        LibraryDbContext library,MediaStorageRouter router,IConfiguration config,bool workerOnly,CancellationToken ct)
    {
        if(!config.GetValue<bool>("MediaMaintenance:ReconciliationEnabled") ||
            !config.GetValue<bool>("MediaMaintenance:ReplicaDeletionEnabled")) return Results.StatusCode(503);
        await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
        var hold=await db.ReplicaDisposals.SingleOrDefaultAsync(x=>x.TenantId==tenant && x.Id==id,ct);
        if(hold is null) return Results.NotFound();
        if(!string.Equals(hold.Status, "Held", StringComparison.Ordinal) || (workerOnly && !hold.DeletionStarted) || hold.EligibleUtc>DateTimeOffset.UtcNow || input.RowVersion is null ||
            !hold.RowVersion.SequenceEqual(input.RowVersion) || !await EligibleAsync(db,library,hold,ct)) return Results.Conflict();
        using var deadline=CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(TimeSpan.FromMinutes(10));
        if(!await PrimaryExistsAsync(db,router,hold,deadline.Token)) return Results.Conflict("Primary verification failed.");
        var target=router.Resolve(hold.LocationCode);
        if(!await StorageDeletionGuard.IsSafeAsync(target,hold.ObjectPrefix,ct)) return Results.Conflict("Versioned storage or incomplete multipart upload.");
        var uploads=await target.Client.ListMultipartUploadsAsync(new ListMultipartUploadsRequest
            { BucketName=target.Options.Bucket,Prefix=hold.ObjectPrefix,MaxUploads=1 },ct);
        if(uploads.IsTruncated==true || (uploads.MultipartUploads?.Count??0)>0)
            return Results.Conflict("Incomplete multipart uploads require maintenance review.");
        var page=await target.Client.ListObjectsV2Async(new ListObjectsV2Request
            { BucketName=target.Options.Bucket,Prefix=hold.ObjectPrefix,MaxKeys=100 },ct);
        var objects=page.S3Objects??[];
        foreach(var key in objects.Select(item=>item.Key))
        {
            if(!key.StartsWith(hold.ObjectPrefix,StringComparison.Ordinal) ||
                (string.Equals(hold.Kind, "Original", StringComparison.Ordinal) ? !string.Equals(key, hold.ObjectPrefix, StringComparison.Ordinal) : !AllowedHlsName(key[hold.ObjectPrefix.Length..])))
                return Results.Conflict("Unexpected object; manual review required.");
        }
        if(!hold.DeletionStarted) { hold.DeletionStarted=true; await db.SaveChangesAsync(ct); }
        await tx.CommitAsync(ct);
        foreach(var item in objects)
            await target.Client.DeleteObjectAsync(new DeleteObjectRequest{BucketName=target.Options.Bucket,Key=item.Key},ct);
        return Results.Ok(new { processed=objects.Count,rowVersion=hold.RowVersion,requiresAbsenceConfirmation=true });
    }
    private static async Task<IResult> Confirm(Guid tenant,Guid id,Request input,MediaAssetDbContext db,LibraryDbContext library,
        MediaStorageRouter router,TenantAccess access,ClaimsPrincipal user,IConfiguration config,CancellationToken ct)
    {
        if(!await Allowed(access,user,tenant,ct)) return Results.NotFound();
        if(!config.GetValue<bool>("MediaMaintenance:ReconciliationEnabled")) return Results.StatusCode(503);
        await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
        var hold=await db.ReplicaDisposals.SingleOrDefaultAsync(x=>x.TenantId==tenant && x.Id==id,ct);
        if(hold is null) return Results.NotFound();
        if(!string.Equals(hold.Status, "Held", StringComparison.Ordinal) || hold.EligibleUtc>DateTimeOffset.UtcNow || input.RowVersion is null ||
            !hold.RowVersion.SequenceEqual(input.RowVersion) || !await EligibleAsync(db,library,hold,ct)) return Results.Conflict();
        var target=router.Resolve(hold.LocationCode);
        if(!await StorageDeletionGuard.IsSafeAsync(target,hold.ObjectPrefix,ct)) return Results.Conflict("Versioned storage or incomplete multipart upload.");
        var objects=await target.Client.ListObjectsV2Async(new ListObjectsV2Request
            { BucketName=target.Options.Bucket,Prefix=hold.ObjectPrefix,MaxKeys=1 },ct);
        var uploads=await target.Client.ListMultipartUploadsAsync(new ListMultipartUploadsRequest
            { BucketName=target.Options.Bucket,Prefix=hold.ObjectPrefix,MaxUploads=1 },ct);
        if(objects.IsTruncated==true || (objects.S3Objects?.Count??0)>0 || uploads.IsTruncated==true ||
            (uploads.MultipartUploads?.Count??0)>0) return Results.Conflict("Objects or uploads still exist.");
        using var deadline=CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(TimeSpan.FromMinutes(10));
        if(!await PrimaryExistsAsync(db,router,hold,deadline.Token)) return Results.Conflict("Primary verification failed.");
        if(string.Equals(hold.Kind, "Original", StringComparison.Ordinal))
            db.Replicas.Remove(await db.Replicas.SingleAsync(x=>x.TenantId==tenant && x.Id==hold.ReplicaId,ct));
        else
            db.VariantReplicas.Remove(await db.VariantReplicas.SingleAsync(x=>x.TenantId==tenant && x.Id==hold.ReplicaId,ct));
        hold.Status="Deleted"; hold.ResolvedUtc=DateTimeOffset.UtcNow; hold.ResolvedBy=Actor(user);
        await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
        return Results.NoContent();
    }
}
