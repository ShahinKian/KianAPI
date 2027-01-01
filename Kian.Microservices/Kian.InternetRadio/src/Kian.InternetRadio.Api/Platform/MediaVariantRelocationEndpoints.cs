using System.Security.Claims;
using System.Security.Cryptography;
using Amazon.S3.Model;
using Kian.InternetRadio.Api.Platform.Infrastructure;
using Kian.InternetRadio.Api.Tenancy;
using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Api.Platform;

public static class MediaVariantRelocationEndpoints
{
    public static void Map(WebApplication app)
    {
        var g=app.MapGroup("/api/v1/tenants/{tenant:guid}/media-variant-relocations")
            .RequireAuthorization("PlatformAdmin").RequireRateLimiting("tenant-api");
        g.MapGet("/",List);
        g.MapPost("/replicas/{replica:guid}",Reserve);
        g.MapPost("/{id:guid}/promote",Promote);
        g.MapPost("/{id:guid}/retry-copy",RetryCopy);
        g.MapPost("/{id:guid}/cancel",Cancel);
        g.MapPost("/{id:guid}/confirm-cancelled",ConfirmCancelled);
        g.MapPost("/{id:guid}/confirm-source-absence",Confirm);
    }
    private static Task<bool> Allowed(TenantAccess access,ClaimsPrincipal user,Guid tenant,CancellationToken ct)=>
        access.Companies(user).AnyAsync(x=>x.PublicId==tenant,ct);
    private static async Task<IResult> List(Guid tenant,MediaAssetDbContext db,TenantAccess access,ClaimsPrincipal user,CancellationToken ct,int page=1,int size=25)
    {
        if(!await Allowed(access,user,tenant,ct)) return Results.NotFound();
        if(page is <1 or >100000 || size is <1 or >100) return Results.BadRequest();
        return Results.Ok(await db.VariantRelocations.AsNoTracking().Where(x=>x.TenantId==tenant)
            .OrderByDescending(x=>x.CreatedUtc).ThenBy(x=>x.Id).Skip((page-1)*size).Take(size).ToListAsync(ct));
    }
    internal static async Task<bool> Eligible(MediaAssetDbContext db,LibraryDbContext library,MediaVariant variant,CancellationToken ct)
    {
        var asset=await db.Assets.AsNoTracking().SingleOrDefaultAsync(x=>x.TenantId==variant.TenantId && x.Id==variant.AssetId &&
            x.Status=="Ready" && !x.ReprocessRequested && x.ProcessingLeaseId==null,ct);
        return asset is not null && string.Equals(variant.Format, "HLS", StringComparison.Ordinal) &&
            string.Equals(variant.ObjectPrefix, $"tenants/{variant.TenantId:D}/assets/{variant.AssetId:D}/hls/{variant.Id:D}/", StringComparison.Ordinal) &&
            await library.Contents.AnyAsync(x=>x.TenantId==variant.TenantId && x.Id==asset.ContentId && x.Status=="Archived",ct) &&
            !await library.PlaybackSessions.AnyAsync(x=>x.TenantId==variant.TenantId && x.AssetId==variant.AssetId &&
                x.EndedUtc==null && x.ExpiresUtc>DateTimeOffset.UtcNow,ct) &&
            !await db.VariantDisposals.AnyAsync(x=>x.TenantId==variant.TenantId && x.VariantId==variant.Id && x.Status=="Held",ct) &&
            !await db.VariantReplicas.AnyAsync(x=>x.TenantId==variant.TenantId && x.VariantId==variant.Id && x.Status!="Verified",ct);
    }
    private static async Task<IResult> Reserve(Guid tenant,Guid replica,MediaAssetDbContext db,LibraryDbContext library,
        MediaStorageRouter router,MediaStorageQuota quota,TenantAccess access,ClaimsPrincipal user,IConfiguration config,CancellationToken ct,bool autoCopy=false)
    {
        if(!await Allowed(access,user,tenant,ct)) return Results.NotFound();
        if(!config.GetValue<bool>("MediaMaintenance:HlsRelocationEnabled") || (autoCopy && !config.GetValue<bool>("MediaMaintenance:HlsRelocationCopyEnabled"))) return Results.StatusCode(503);
        if(!long.TryParse(user.FindFirst(ClaimTypes.NameIdentifier)?.Value, System.Globalization.CultureInfo.InvariantCulture,out var actor)) return Results.Forbid();
        var limit=await quota.LimitAsync(tenant,ct);
        await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
        var copy=await db.VariantReplicas.SingleOrDefaultAsync(x=>x.TenantId==tenant && x.Id==replica &&
            x.Status=="Verified" && x.ObjectCount>0,ct);
        if(copy is null) return Results.NotFound();
        var row=await db.Variants.SingleAsync(x=>x.TenantId==tenant && x.Id==copy.VariantId && x.AssetId==copy.AssetId,ct);
        if(!await Eligible(db,library,row,ct) || row.SizeBytes!=copy.SizeBytes || string.Equals(row.StorageLocationCode, copy.DestinationCode, StringComparison.Ordinal) ||
            !router.Contains(copy.DestinationCode) || !router.Contains(row.StorageLocationCode) ||
            await db.ReplicaDisposals.AnyAsync(x=>x.TenantId==tenant && x.Kind=="HLS" && x.ReplicaId==copy.Id && x.Status=="Held",ct) ||
            await db.VariantRelocations.AnyAsync(x=>x.TenantId==tenant && x.VariantId==row.Id && x.Status!="Released",ct))
            return Results.Conflict();
        if(!await quota.CanReserveAsync(db,tenant,row.SizeBytes,limit,ct) ||
            !await StorageRegionPolicy.AllowsAsync(db,tenant,copy.DestinationCode,ct) ||
            !await StorageAdmission.FitsAsync(db,copy.DestinationCode,row.SizeBytes,ct)) return Results.Conflict("Insufficient capacity.");
        if(!await StorageRegionPolicy.AllowsAsync(db,tenant,row.StorageLocationCode,ct))return Results.Conflict("Storage country not permitted.");
        var move=new MediaVariantRelocation{TenantId=tenant,AssetId=row.AssetId,VariantId=row.Id,ReplicaId=copy.Id,
            SourceCode=row.StorageLocationCode,DestinationCode=copy.DestinationCode,ObjectPrefix=row.ObjectPrefix,
            SizeBytes=row.SizeBytes,CreatedBy=actor,CreatedUtc=DateTimeOffset.UtcNow,AutoCopy=autoCopy};
        db.VariantRelocations.Add(move); await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
        return Results.Accepted(value:move);
    }
    public sealed record Request(byte[] RowVersion);
    private static async Task<IResult> Cancel(Guid tenant,Guid id,Request input,MediaAssetDbContext db,
        TenantAccess access,ClaimsPrincipal user,IConfiguration config,CancellationToken ct)
    {
        if(!await Allowed(access,user,tenant,ct)) return Results.NotFound();
        if(!config.GetValue<bool>("MediaMaintenance:HlsRelocationEnabled")) return Results.StatusCode(503);
        if(!long.TryParse(user.FindFirst(ClaimTypes.NameIdentifier)?.Value, System.Globalization.CultureInfo.InvariantCulture,out var actor)) return Results.Forbid();
        await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
        var move=await db.VariantRelocations.SingleOrDefaultAsync(x=>x.TenantId==tenant && x.Id==id,ct);
        if(move is null) return Results.NotFound();
        if(!string.Equals(move.Status, "Pending", StringComparison.Ordinal) || move.CopyLeaseId!=null || input.RowVersion is null ||
            !move.RowVersion.SequenceEqual(input.RowVersion)) return Results.Conflict("Copy must stop before cancellation.");
        move.Status="CancelHeld"; move.CancelledUtc=DateTimeOffset.UtcNow; move.CancelledBy=actor;
        await db.SaveChangesAsync(ct); await tx.CommitAsync(ct); return Results.Ok(move);
    }
    private static async Task<IResult> ConfirmCancelled(Guid tenant,Guid id,Request input,MediaAssetDbContext db,
        MediaStorageRouter router,TenantAccess access,ClaimsPrincipal user,IConfiguration config,CancellationToken ct)
    {
        if(!await Allowed(access,user,tenant,ct)) return Results.NotFound();
        if(!config.GetValue<bool>("MediaMaintenance:HlsRelocationEnabled") ||
            !config.GetValue<bool>("MediaMaintenance:ReconciliationEnabled")) return Results.StatusCode(503);
        await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
        var move=await db.VariantRelocations.SingleOrDefaultAsync(x=>x.TenantId==tenant && x.Id==id,ct);
        if(move is null) return Results.NotFound();
        if(!string.Equals(move.Status, "CancelHeld", StringComparison.Ordinal) || move.CopyLeaseId!=null || move.CancelledUtc is null ||
            move.CancelledUtc>DateTimeOffset.UtcNow.AddDays(-7) || input.RowVersion is null ||
            !move.RowVersion.SequenceEqual(input.RowVersion)) return Results.Conflict();
        if(string.Equals(move.SourceCode, move.DestinationCode, StringComparison.Ordinal) || !string.Equals(move.ObjectPrefix, $"tenants/{tenant:D}/assets/{move.AssetId:D}/hls/{move.VariantId:D}/", StringComparison.Ordinal) ||
            !await db.Variants.AnyAsync(x=>x.TenantId==tenant && x.Id==move.VariantId && x.AssetId==move.AssetId &&
                x.StorageLocationCode==move.SourceCode && x.ObjectPrefix==move.ObjectPrefix && x.SizeBytes==move.SizeBytes,ct))
            return Results.Conflict("Canonical source changed.");
        var target=router.Resolve(move.DestinationCode);
        if(!await StorageDeletionGuard.IsSafeAsync(target,move.ObjectPrefix,ct)) return Results.Conflict("Unsafe destination storage state.");
        var objects=await target.Client.ListObjectsV2Async(new ListObjectsV2Request
            { BucketName=target.Options.Bucket,Prefix=move.ObjectPrefix,MaxKeys=1 },ct);
        if(objects.IsTruncated==true || (objects.S3Objects?.Count??0)>0) return Results.Conflict("Staged objects remain.");
        move.Status="Released"; move.ReleasedUtc=DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct); await tx.CommitAsync(ct); return Results.NoContent();
    }
    private static async Task<IResult> RetryCopy(Guid tenant,Guid id,Request input,MediaAssetDbContext db,
        TenantAccess access,ClaimsPrincipal user,IConfiguration config,CancellationToken ct)
    {
        if(!await Allowed(access,user,tenant,ct)) return Results.NotFound();
        if(!config.GetValue<bool>("MediaMaintenance:HlsRelocationEnabled") ||
            !config.GetValue<bool>("MediaMaintenance:HlsRelocationCopyEnabled")) return Results.StatusCode(503);
        var move=await db.VariantRelocations.SingleOrDefaultAsync(x=>x.TenantId==tenant && x.Id==id,ct);
        if(move is null) return Results.NotFound();
        if(!string.Equals(move.Status, "Pending", StringComparison.Ordinal) || !move.AutoCopy || move.CopyLeaseId!=null || move.DestinationVerifiedUtc!=null ||
            move.CopyAttempts<3 || input.RowVersion is null || !move.RowVersion.SequenceEqual(input.RowVersion)) return Results.Conflict();
        move.CopyAttempts=0; move.CopyError=null;
        try { await db.SaveChangesAsync(ct); } catch(DbUpdateConcurrencyException) { return Results.Conflict(); }
        return Results.Accepted(value:move);
    }
    private static async Task<IResult> Promote(Guid tenant,Guid id,Request input,MediaAssetDbContext db,LibraryDbContext library,
        MediaStorageRouter router,TenantAccess access,ClaimsPrincipal user,IConfiguration config,CancellationToken ct)
    {
        if(!await Allowed(access,user,tenant,ct)) return Results.NotFound();
        if(!config.GetValue<bool>("MediaMaintenance:HlsRelocationEnabled")) return Results.StatusCode(503);
        var move=await db.VariantRelocations.AsNoTracking().SingleOrDefaultAsync(x=>x.TenantId==tenant && x.Id==id,ct);
        if(move is null) return Results.NotFound();
        if(!string.Equals(move.Status, "Pending", StringComparison.Ordinal) || move.CopyLeaseId!=null || (move.AutoCopy && move.DestinationVerifiedUtc==null) || input.RowVersion is null || !move.RowVersion.SequenceEqual(input.RowVersion)) return Results.Conflict();
        var copy=await db.VariantReplicas.AsNoTracking().SingleOrDefaultAsync(x=>x.TenantId==tenant && x.Id==move.ReplicaId &&
            x.VariantId==move.VariantId && x.AssetId==move.AssetId && x.Status=="Verified" && x.DestinationCode==move.DestinationCode,ct);
        if(copy is null) return Results.Conflict();
        using var deadline=CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(TimeSpan.FromMinutes(10));
        if(!await StorageRegionPolicy.AllowsAsync(db,tenant,move.DestinationCode,ct))return Results.Conflict("Storage country not permitted.");
        var target=router.Resolve(move.DestinationCode);
        // Operator stages the canonical prefix from the verified replica in exclusive maintenance.
        if(!move.AutoCopy && !await EqualPrefixes(target,HlsReplicaWorker.Prefix(copy),move.ObjectPrefix,move.SizeBytes,copy.ObjectCount,deadline.Token))
            return Results.Conflict("Canonical destination is incomplete or differs from verified copy.");
        await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
        var current=await db.VariantRelocations.SingleAsync(x=>x.TenantId==tenant && x.Id==id,ct);
        var row=await db.Variants.SingleOrDefaultAsync(x=>x.TenantId==tenant && x.Id==move.VariantId && x.AssetId==move.AssetId,ct);
        if(row is null || !string.Equals(current.Status, "Pending", StringComparison.Ordinal) || current.CopyLeaseId!=null || (current.AutoCopy && current.DestinationVerifiedUtc==null) || !current.RowVersion.SequenceEqual(input.RowVersion) ||
            !string.Equals(row.StorageLocationCode, move.SourceCode, StringComparison.Ordinal) || !string.Equals(row.ObjectPrefix, move.ObjectPrefix, StringComparison.Ordinal) || row.SizeBytes!=move.SizeBytes ||
            !await Eligible(db,library,row,ct) || !await StorageRegionPolicy.AllowsAsync(db,tenant,move.DestinationCode,ct) || !await db.StorageLocations.AnyAsync(x=>x.Code==move.DestinationCode && x.Enabled,ct) ||
            !await db.VariantReplicas.AnyAsync(x=>x.TenantId==tenant && x.Id==copy.Id && x.Status=="Verified" && x.RowVersion==copy.RowVersion,ct))
            return Results.Conflict();
        row.StorageLocationCode=move.DestinationCode; current.Status="Promoted"; current.PromotedUtc=DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct); await tx.CommitAsync(ct); return Results.Ok(current);
    }
    internal static async Task<Dictionary<string,long>?> Inventory(MediaStorageTarget target,string prefix,long expected,int count,CancellationToken ct)
    {
        var result=new Dictionary<string,long>(StringComparer.Ordinal); long sum=0;
        var request=new ListObjectsV2Request{BucketName=target.Options.Bucket,Prefix=prefix,MaxKeys=1000};
        while(true)
        {
            var page=await target.Client.ListObjectsV2Async(request,ct);
            foreach(var item in page.S3Objects??[])
            {
                if(!item.Key.StartsWith(prefix,StringComparison.Ordinal)) return null;
                var name=item.Key[prefix.Length..]; var size=item.Size.GetValueOrDefault();
                if(size<=0 || size>64*1024*1024 || !System.Text.RegularExpressions.Regex.IsMatch(name,
                    @"^(master\.m3u8|((v[0-9]{1,4}|[as][0-7])/)?(index\.m3u8|seg[0-9]{6}\.(ts|vtt)))$", System.Text.RegularExpressions.RegexOptions.ExplicitCapture, TimeSpan.FromSeconds(1)) ||
                    !result.TryAdd(name,size)) return null;
                sum=checked(sum+size); if(sum>expected || result.Count>count || result.Count>250000) return null;
            }
            if(page.IsTruncated!=true) return sum==expected && result.Count==count?result:null;
            if(string.IsNullOrEmpty(page.NextContinuationToken) || string.Equals(page.NextContinuationToken, request.ContinuationToken, StringComparison.Ordinal)) return null;
            request.ContinuationToken=page.NextContinuationToken;
        }
    }
    internal static async Task<bool> EqualPrefixes(MediaStorageTarget target,string a,string b,long size,int count,CancellationToken ct)
    {
        if(string.Equals(a, b, StringComparison.Ordinal) || count<=0) return false;
        var first=await Inventory(target,a,size,count,ct); var second=await Inventory(target,b,size,count,ct);
        if(first is null || second is null) return false;
        foreach(var item in first)
        {
            if(!second.TryGetValue(item.Key,out var bytes) || bytes!=item.Value) return false;
            using var one=await target.Client.GetObjectAsync(new GetObjectRequest{BucketName=target.Options.Bucket,Key=a+item.Key},ct);
            using var two=await target.Client.GetObjectAsync(new GetObjectRequest{BucketName=target.Options.Bucket,Key=b+item.Key},ct);
            if(one.ContentLength!=bytes || two.ContentLength!=bytes) return false;
            var firstHash=await SHA256.HashDataAsync(one.ResponseStream,ct);
            var secondHash=await SHA256.HashDataAsync(two.ResponseStream,ct);
            if(!CryptographicOperations.FixedTimeEquals(firstHash,secondHash)) return false;
        }
        return true;
    }
    private static async Task<IResult> Confirm(Guid tenant,Guid id,Request input,MediaAssetDbContext db,LibraryDbContext library,
        MediaStorageRouter router,TenantAccess access,ClaimsPrincipal user,IConfiguration config,CancellationToken ct)
    {
        if(!await Allowed(access,user,tenant,ct)) return Results.NotFound();
        if(!config.GetValue<bool>("MediaMaintenance:HlsRelocationEnabled") || !config.GetValue<bool>("MediaMaintenance:ReconciliationEnabled"))
            return Results.StatusCode(503);
        await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
        var move=await db.VariantRelocations.SingleOrDefaultAsync(x=>x.TenantId==tenant && x.Id==id,ct);
        if(move is null) return Results.NotFound();
        if(!string.Equals(move.Status, "Promoted", StringComparison.Ordinal) || move.PromotedUtc is null || move.PromotedUtc>DateTimeOffset.UtcNow.AddDays(-7) ||
            input.RowVersion is null || !move.RowVersion.SequenceEqual(input.RowVersion)) return Results.Conflict();
        var row=await db.Variants.SingleOrDefaultAsync(x=>x.TenantId==tenant && x.Id==move.VariantId && x.AssetId==move.AssetId,ct);
        var copy=await db.VariantReplicas.AsNoTracking().SingleOrDefaultAsync(x=>x.TenantId==tenant && x.Id==move.ReplicaId &&
            x.Status=="Verified" && x.DestinationCode==move.DestinationCode,ct);
        if(row is null || copy is null || !string.Equals(row.StorageLocationCode, move.DestinationCode, StringComparison.Ordinal) || !string.Equals(row.ObjectPrefix, move.ObjectPrefix, StringComparison.Ordinal) ||
            row.SizeBytes!=move.SizeBytes || !await Eligible(db,library,row,ct)) return Results.Conflict();
        var source=router.Resolve(move.SourceCode);
        if(!await StorageDeletionGuard.IsSafeAsync(source,move.ObjectPrefix,ct)) return Results.Conflict("Unsafe storage state.");
        var page=await source.Client.ListObjectsV2Async(new ListObjectsV2Request{BucketName=source.Options.Bucket,Prefix=move.ObjectPrefix,MaxKeys=1},ct);
        if(page.IsTruncated==true || (page.S3Objects?.Count??0)>0) return Results.Conflict("Source objects remain.");
        using var deadline=CancellationTokenSource.CreateLinkedTokenSource(ct); deadline.CancelAfter(TimeSpan.FromMinutes(10));
        if(!await EqualPrefixes(router.Resolve(move.DestinationCode),HlsReplicaWorker.Prefix(copy),move.ObjectPrefix,move.SizeBytes,copy.ObjectCount,deadline.Token))
            return Results.Conflict("Destination verification failed.");
        move.Status="Released"; move.ReleasedUtc=DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct); await tx.CommitAsync(ct); return Results.NoContent();
    }
}
