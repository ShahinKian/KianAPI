using System.Security.Claims;
using System.Security.Cryptography;
using Amazon.S3;
using Amazon.S3.Model;
using Kian.InternetRadio.Api.Platform.Infrastructure;
using Kian.InternetRadio.Api.Tenancy;
using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Api.Platform;

// Maintenance-only relocation. The destination canonical object is staged externally,
// then verified in full before the database pointer changes. No source deletion here.
public static class MediaRelocationEndpoints
{
    public static void Map(WebApplication app)
    {
        var g=app.MapGroup("/api/v1/tenants/{tenant:guid}/media-relocations")
            .RequireAuthorization("PlatformAdmin").RequireRateLimiting("tenant-api");
        g.MapGet("/",List);
        g.MapPost("/assets/{asset:guid}",Reserve);
        g.MapPost("/replicas/{replica:guid}/recover",Recover);
        g.MapPost("/{id:guid}/promote",Promote);
        g.MapPost("/{id:guid}/retry-copy",RetryCopy);
        g.MapPost("/{id:guid}/cancel",Cancel);
        g.MapPost("/{id:guid}/confirm-cancelled",ConfirmCancelled);
        g.MapPost("/{id:guid}/confirm-source-absence",Release);
    }
    private static Task<bool> Allowed(TenantAccess access,ClaimsPrincipal user,Guid tenant,CancellationToken ct)=>
        access.Companies(user).AnyAsync(x=>x.PublicId==tenant,ct);
    private static async Task<IResult> List(Guid tenant,MediaAssetDbContext db,TenantAccess access,ClaimsPrincipal user,
        CancellationToken ct,int page=1,int size=25)
    {
        if(!await Allowed(access,user,tenant,ct)) return Results.NotFound();
        if(page is <1 or >100000 || size is <1 or >100) return Results.BadRequest();
        return Results.Ok(await db.Relocations.AsNoTracking().Where(x=>x.TenantId==tenant)
            .OrderByDescending(x=>x.CreatedUtc).ThenBy(x=>x.Id).Skip((page-1)*size).Take(size).ToListAsync(ct));
    }
    public sealed record ReserveRequest(string DestinationCode,bool AutoCopy=false,string Purpose="Move");
    private static async Task<IResult> Reserve(Guid tenant,Guid asset,ReserveRequest input,MediaAssetDbContext db,
        MediaStorageRouter router,MediaStorageQuota quota,LibraryDbContext library,TenantAccess access,ClaimsPrincipal user,IConfiguration config,CancellationToken ct)
    {
        if(!await Allowed(access,user,tenant,ct)) return Results.NotFound();
        if(!config.GetValue<bool>("MediaMaintenance:RelocationEnabled")) return Results.StatusCode(503);
        if(string.IsNullOrWhiteSpace(input.DestinationCode) || !router.Contains(input.DestinationCode) ||
            !long.TryParse(user.FindFirst(ClaimTypes.NameIdentifier)?.Value, System.Globalization.CultureInfo.InvariantCulture,out var actor)) return Results.BadRequest();
        if(input.Purpose is not ("Move" or "Archive" or "Restore")) return Results.BadRequest();
        if(input.AutoCopy && !config.GetValue<bool>("MediaMaintenance:RelocationCopyEnabled")) return Results.StatusCode(503);
        var limit=await quota.LimitAsync(tenant,ct);
        await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
        var row=await db.Assets.SingleOrDefaultAsync(x=>x.TenantId==tenant && x.Id==asset && x.Status=="Ready",ct);
        if(row is null) return Results.NotFound();
        if(!Eligible(row) || string.Equals(row.StorageLocationCode, input.DestinationCode, StringComparison.Ordinal) || !router.Contains(row.StorageLocationCode) ||
            await db.Relocations.AnyAsync(x=>x.TenantId==tenant && x.AssetId==asset && x.Status!="Released",ct) ||
            await db.Replicas.AnyAsync(x=>x.TenantId==tenant && x.AssetId==asset && x.Status!="Verified",ct))
            return Results.Conflict("Asset is busy or relocation already exists.");
        var source=await db.StorageLocations.AsNoTracking().SingleAsync(x=>x.Code==row.StorageLocationCode,ct);
        var destination=await db.StorageLocations.AsNoTracking().SingleOrDefaultAsync(x=>x.Code==input.DestinationCode,ct);
        if(destination is null || !destination.Enabled) return Results.Conflict();
        if(string.Equals(input.Purpose, "Archive", StringComparison.Ordinal))
        {
            var days=await db.RetentionPolicies.Where(x=>x.TenantId==tenant).Select(x=>(int?)x.ArchiveCandidateDays).SingleOrDefaultAsync(ct)??365;
            if(source.IsArchive || !destination.IsArchive || row.CreatedUtc>DateTimeOffset.UtcNow.AddDays(-days) ||
                !await library.Contents.AnyAsync(x=>x.TenantId==tenant && x.Id==row.ContentId && x.Status=="Archived",ct) ||
                await library.PlaybackSessions.AnyAsync(x=>x.TenantId==tenant && x.AssetId==asset && x.EndedUtc==null && x.ExpiresUtc>DateTimeOffset.UtcNow,ct))
                return Results.Conflict("Asset is not eligible for archive.");
        }
        else if(string.Equals(input.Purpose, "Restore", StringComparison.Ordinal) ? !source.IsArchive || destination.IsArchive : source.IsArchive || destination.IsArchive)
            return Results.Conflict("Invalid storage class transition.");
        if(!await quota.CanReserveAsync(db,tenant,row.SizeBytes,limit,ct) ||
            !await StorageRegionPolicy.AllowsAsync(db,tenant,input.DestinationCode,ct) ||
            !await StorageAdmission.FitsAsync(db,input.DestinationCode,row.SizeBytes,ct)) return Results.Conflict("Insufficient capacity.");
        if(!await StorageRegionPolicy.AllowsAsync(db,tenant,row.StorageLocationCode,ct))return Results.Conflict("Storage country not permitted.");
        var move=new MediaRelocation { TenantId=tenant,AssetId=asset,SourceCode=row.StorageLocationCode,
            DestinationCode=input.DestinationCode,Sha256=row.Sha256!,SizeBytes=row.SizeBytes,
            CreatedBy=actor,CreatedUtc=DateTimeOffset.UtcNow,AutoCopy=input.AutoCopy,Purpose=input.Purpose };
        db.Relocations.Add(move); await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
        return Results.Accepted(value:move);
    }
    private static async Task<IResult> Recover(Guid tenant,Guid replica,MediaAssetDbContext db,LibraryDbContext library,
        MediaStorageRouter router,MediaStorageQuota quota,TenantAccess access,ClaimsPrincipal user,IConfiguration config,CancellationToken ct)
    {
        if(!await Allowed(access,user,tenant,ct)) return Results.NotFound();
        if(!config.GetValue<bool>("MediaMaintenance:RelocationEnabled") ||
            !config.GetValue<bool>("MediaMaintenance:RelocationCopyEnabled") ||
            !config.GetValue<bool>("MediaMaintenance:ReplicaRecoveryEnabled")) return Results.StatusCode(503);
        if(!long.TryParse(user.FindFirst(ClaimTypes.NameIdentifier)?.Value, System.Globalization.CultureInfo.InvariantCulture,out var actor)) return Results.Forbid();
        var limit=await quota.LimitAsync(tenant,ct);
        await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
        var copy=await db.Replicas.AsNoTracking().SingleOrDefaultAsync(x=>x.TenantId==tenant && x.Id==replica &&
            x.Status=="Verified" && x.LeaseId==null,ct);
        if(copy is null) return Results.NotFound();
        var row=await db.Assets.SingleOrDefaultAsync(x=>x.TenantId==tenant && x.Id==copy.AssetId,ct);
        if(row is null || !Eligible(row) || !string.Equals(row.Sha256, copy.Sha256, StringComparison.Ordinal) || row.SizeBytes!=copy.SizeBytes ||
            row.SizeBytes>MediaReplicaEndpoints.MaxCopyBytes || string.Equals(row.StorageLocationCode, copy.DestinationCode, StringComparison.Ordinal) ||
            !router.Contains(row.StorageLocationCode) || !router.Contains(copy.DestinationCode) ||
            !await db.StorageLocations.AnyAsync(x=>x.Code==copy.DestinationCode && x.Enabled && !x.IsArchive,ct) ||
            await db.ReplicaDisposals.AnyAsync(x=>x.TenantId==tenant && x.Kind=="Original" && x.ReplicaId==copy.Id && x.Status=="Held",ct) ||
            await db.Relocations.AnyAsync(x=>x.TenantId==tenant && x.AssetId==row.Id && x.Status!="Released",ct) ||
            await db.Replicas.AnyAsync(x=>x.TenantId==tenant && x.AssetId==row.Id && x.Status!="Verified",ct) ||
            !await library.Contents.AnyAsync(x=>x.TenantId==tenant && x.Id==row.ContentId && x.Status=="Archived",ct) ||
            await library.PlaybackSessions.AnyAsync(x=>x.TenantId==tenant && x.AssetId==row.Id && x.EndedUtc==null && x.ExpiresUtc>DateTimeOffset.UtcNow,ct))
            return Results.Conflict("Recovery requires an archived asset, verified active replica and no active jobs or sessions.");
        if(!await quota.CanReserveAsync(db,tenant,row.SizeBytes,limit,ct) ||
            !await StorageRegionPolicy.AllowsAsync(db,tenant,copy.DestinationCode,ct) ||
            !await StorageAdmission.FitsAsync(db,copy.DestinationCode,row.SizeBytes,ct)) return Results.Conflict("Insufficient capacity.");
        var move=new MediaRelocation { TenantId=tenant,AssetId=row.Id,SourceCode=row.StorageLocationCode,
            DestinationCode=copy.DestinationCode,Sha256=copy.Sha256,SizeBytes=copy.SizeBytes,RecoveryReplicaId=copy.Id,
            CreatedBy=actor,CreatedUtc=DateTimeOffset.UtcNow,AutoCopy=true,Purpose="Restore" };
        db.Relocations.Add(move); await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
        return Results.Accepted(value:move);
    }
    private static bool Eligible(MediaAsset row)=>string.Equals(row.Status, "Ready", StringComparison.Ordinal) && !row.ReprocessRequested &&
        row.ProcessingLeaseId==null && row.ReservedDerivativeBytes==0 && row.SizeBytes>0 &&
        row.Sha256 is {Length:64} && row.Sha256.All(char.IsAsciiHexDigit) &&
        string.Equals(row.StorageKey, MultipartMediaStore.Key(row.TenantId,row.Id), StringComparison.Ordinal);
    public sealed record ChangeRequest(byte[] RowVersion);
    private static async Task<IResult> Cancel(Guid tenant,Guid id,ChangeRequest input,MediaAssetDbContext db,
        TenantAccess access,ClaimsPrincipal user,IConfiguration config,CancellationToken ct)
    {
        if(!await Allowed(access,user,tenant,ct)) return Results.NotFound();
        if(!config.GetValue<bool>("MediaMaintenance:RelocationEnabled")) return Results.StatusCode(503);
        if(!long.TryParse(user.FindFirst(ClaimTypes.NameIdentifier)?.Value, System.Globalization.CultureInfo.InvariantCulture,out var actor)) return Results.Forbid();
        await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
        var move=await db.Relocations.SingleOrDefaultAsync(x=>x.TenantId==tenant && x.Id==id,ct);
        if(move is null) return Results.NotFound();
        if(!string.Equals(move.Status, "PendingVerification", StringComparison.Ordinal) || move.CopyLeaseId!=null || input.RowVersion is null ||
            !move.RowVersion.SequenceEqual(input.RowVersion)) return Results.Conflict("Copy must be stopped before cancellation.");
        move.Status="CancelHeld"; move.CancelledUtc=DateTimeOffset.UtcNow; move.CancelledBy=actor;
        await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
        return Results.Ok(move);
    }
    private static async Task<IResult> ConfirmCancelled(Guid tenant,Guid id,ChangeRequest input,MediaAssetDbContext db,
        MediaStorageRouter router,TenantAccess access,ClaimsPrincipal user,IConfiguration config,CancellationToken ct)
    {
        if(!await Allowed(access,user,tenant,ct)) return Results.NotFound();
        if(!config.GetValue<bool>("MediaMaintenance:RelocationEnabled") ||
            !config.GetValue<bool>("MediaMaintenance:ReconciliationEnabled")) return Results.StatusCode(503);
        await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
        var move=await db.Relocations.SingleOrDefaultAsync(x=>x.TenantId==tenant && x.Id==id,ct);
        if(move is null) return Results.NotFound();
        if(!string.Equals(move.Status, "CancelHeld", StringComparison.Ordinal) || move.CancelledUtc is null || move.CancelledUtc>DateTimeOffset.UtcNow.AddDays(-7) ||
            move.CopyLeaseId!=null || input.RowVersion is null || !move.RowVersion.SequenceEqual(input.RowVersion))
            return Results.Conflict();
        if(!await db.Assets.AnyAsync(x=>x.TenantId==tenant && x.Id==move.AssetId && x.Status=="Ready" &&
            x.StorageLocationCode==move.SourceCode && x.Sha256==move.Sha256 && x.SizeBytes==move.SizeBytes,ct))
            return Results.Conflict("Source identity changed.");
        var key=MultipartMediaStore.Key(tenant,move.AssetId);
        var target=router.Resolve(move.DestinationCode);
        if(!await StorageDeletionGuard.IsSafeAsync(target,key,ct)) return Results.Conflict("Unsafe destination storage state.");
        try
        {
            await target.Client.GetObjectMetadataAsync(new GetObjectMetadataRequest{BucketName=target.Options.Bucket,Key=key},ct);
            return Results.Conflict("Destination object still exists.");
        }
        catch(AmazonS3Exception ex) when(ex.StatusCode==System.Net.HttpStatusCode.NotFound) { /* Missing object is already deleted; cleanup is idempotent. */ }
        // Require an empty multipart listing for this exact canonical key.
        var uploads=await target.Client.ListMultipartUploadsAsync(new ListMultipartUploadsRequest
            { BucketName=target.Options.Bucket,Prefix=key,MaxUploads=1 },ct);
        if(uploads.IsTruncated==true || (uploads.MultipartUploads?.Count??0)>0)
            return Results.Conflict("Destination multipart upload still exists.");
        move.Status="Released";
        await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
        return Results.NoContent();
    }
    private static async Task<IResult> RetryCopy(Guid tenant,Guid id,ChangeRequest input,MediaAssetDbContext db,
        TenantAccess access,ClaimsPrincipal user,IConfiguration config,CancellationToken ct)
    {
        if(!await Allowed(access,user,tenant,ct)) return Results.NotFound();
        if(!config.GetValue<bool>("MediaMaintenance:RelocationEnabled") ||
            !config.GetValue<bool>("MediaMaintenance:RelocationCopyEnabled")) return Results.StatusCode(503);
        var row=await db.Relocations.SingleOrDefaultAsync(x=>x.TenantId==tenant && x.Id==id,ct);
        if(row is null) return Results.NotFound();
        if(!row.AutoCopy || !string.Equals(row.Status, "PendingVerification", StringComparison.Ordinal) || row.CopyLeaseId!=null ||
            row.DestinationVerifiedUtc!=null || row.CopyAttempts<3 || input.RowVersion is null ||
            !row.RowVersion.SequenceEqual(input.RowVersion)) return Results.Conflict();
        row.CopyAttempts=0; row.CopyError=null;
        try { await db.SaveChangesAsync(ct); } catch(DbUpdateConcurrencyException) { return Results.Conflict(); }
        return Results.Accepted(value:row);
    }
    private static async Task<IResult> Promote(Guid tenant,Guid id,ChangeRequest input,MediaAssetDbContext db,
        MediaStorageRouter router,LibraryDbContext library,TenantAccess access,ClaimsPrincipal user,IConfiguration config,CancellationToken ct)
    {
        if(!await Allowed(access,user,tenant,ct)) return Results.NotFound();
        if(!config.GetValue<bool>("MediaMaintenance:RelocationEnabled")) return Results.StatusCode(503);
        var move=await db.Relocations.AsNoTracking().SingleOrDefaultAsync(x=>x.TenantId==tenant && x.Id==id,ct);
        if(move is null) return Results.NotFound();
        if(!string.Equals(move.Status, "PendingVerification", StringComparison.Ordinal) || move.CopyLeaseId!=null || (move.AutoCopy && move.DestinationVerifiedUtc==null) || input.RowVersion is null || !move.RowVersion.SequenceEqual(input.RowVersion))
            return Results.Conflict();
        var key=MultipartMediaStore.Key(tenant,move.AssetId);
        using var deadline=CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(TimeSpan.FromMinutes(10));
        if(!await StorageRegionPolicy.AllowsAsync(db,tenant,move.DestinationCode,ct))return Results.Conflict("Storage country not permitted.");
        if(!move.AutoCopy && !await VerifyAsync(router.Resolve(move.DestinationCode),key,move.SizeBytes,move.Sha256,deadline.Token))
            return Results.Conflict("Destination checksum mismatch or missing object.");
        // The maintenance deployment must exclude all external writes to both canonical keys.
        await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
        var current=await db.Relocations.SingleAsync(x=>x.TenantId==tenant && x.Id==id,ct);
        var row=await db.Assets.SingleOrDefaultAsync(x=>x.TenantId==tenant && x.Id==move.AssetId,ct);
        if(row is null || !Eligible(row) || !string.Equals(row.StorageLocationCode, move.SourceCode, StringComparison.Ordinal) ||
            !string.Equals(row.Sha256, move.Sha256, StringComparison.Ordinal) || row.SizeBytes!=move.SizeBytes || !string.Equals(current.Status, "PendingVerification", StringComparison.Ordinal) || current.CopyLeaseId!=null || (current.AutoCopy && current.DestinationVerifiedUtc==null) ||
            !current.RowVersion.SequenceEqual(input.RowVersion) ||
            await db.Replicas.AnyAsync(x=>x.TenantId==tenant && x.AssetId==row.Id && x.Status!="Verified",ct) ||
            !await StorageRegionPolicy.AllowsAsync(db,tenant,move.DestinationCode,ct) || !await db.StorageLocations.AnyAsync(x=>x.Code==move.DestinationCode && x.Enabled,ct)) return Results.Conflict();
        if(move.RecoveryReplicaId!=null && (!config.GetValue<bool>("MediaMaintenance:ReplicaRecoveryEnabled") ||
            !await db.Replicas.AnyAsync(x=>x.TenantId==tenant && x.Id==move.RecoveryReplicaId && x.AssetId==row.Id && x.Status=="Verified" && x.DestinationCode==move.DestinationCode && x.Sha256==move.Sha256 && x.SizeBytes==move.SizeBytes,ct) ||
            !await db.StorageLocations.AnyAsync(x=>x.Code==move.DestinationCode && x.Enabled && !x.IsArchive,ct))) return Results.Conflict();
        if((string.Equals(move.Purpose, "Archive", StringComparison.Ordinal) || move.RecoveryReplicaId!=null) && (!await library.Contents.AnyAsync(x=>x.TenantId==tenant && x.Id==row.ContentId && x.Status=="Archived",ct) ||
            await library.PlaybackSessions.AnyAsync(x=>x.TenantId==tenant && x.AssetId==row.Id && x.EndedUtc==null && x.ExpiresUtc>DateTimeOffset.UtcNow,ct)))
            return Results.Conflict("Archive eligibility changed.");
        row.StorageLocationCode=move.DestinationCode;
        current.Status="Promoted"; current.PromotedUtc=DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
        return Results.Ok(current);
    }
    private static async Task<bool> VerifyAsync(MediaStorageTarget target,string key,long size,string sha,CancellationToken ct)
    {
        try
        {
            using var obj=await target.Client.GetObjectAsync(new GetObjectRequest{BucketName=target.Options.Bucket,Key=key},ct);
            return obj.ContentLength==size && string.Equals(Convert.ToHexString(await SHA256.HashDataAsync(obj.ResponseStream,ct)),sha,StringComparison.OrdinalIgnoreCase);
        }
        catch(AmazonS3Exception ex) when(ex.StatusCode==System.Net.HttpStatusCode.NotFound) { return false; }
    }
    private static async Task<IResult> Release(Guid tenant,Guid id,ChangeRequest input,MediaAssetDbContext db,
        MediaStorageRouter router,TenantAccess access,ClaimsPrincipal user,IConfiguration config,CancellationToken ct)
    {
        if(!await Allowed(access,user,tenant,ct)) return Results.NotFound();
        if(!config.GetValue<bool>("MediaMaintenance:RelocationEnabled") ||
            !config.GetValue<bool>("MediaMaintenance:ReconciliationEnabled")) return Results.StatusCode(503);
        await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
        var move=await db.Relocations.SingleOrDefaultAsync(x=>x.TenantId==tenant && x.Id==id,ct);
        if(move is null) return Results.NotFound();
        if(!string.Equals(move.Status, "Promoted", StringComparison.Ordinal) || move.PromotedUtc is null || move.PromotedUtc>DateTimeOffset.UtcNow.AddDays(-7) ||
            input.RowVersion is null || !move.RowVersion.SequenceEqual(input.RowVersion)) return Results.Conflict();
        if(!await db.Assets.AnyAsync(x=>x.TenantId==tenant && x.Id==move.AssetId && x.Status=="Ready" &&
            x.StorageLocationCode==move.DestinationCode && x.Sha256==move.Sha256 && x.SizeBytes==move.SizeBytes &&
            !x.ReprocessRequested && x.ProcessingLeaseId==null,ct)) return Results.Conflict();
        var key=MultipartMediaStore.Key(tenant,move.AssetId);
        var destination=router.Resolve(move.DestinationCode);
        using var deadline=CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(TimeSpan.FromMinutes(10));
        if(!await VerifyAsync(destination,key,move.SizeBytes,move.Sha256,deadline.Token)) return Results.Conflict("Destination no longer verified.");
        var source=router.Resolve(move.SourceCode);
        if(!await StorageDeletionGuard.IsSafeAsync(source,key,ct)) return Results.Conflict("Unsafe source storage state.");
        try
        {
            await source.Client.GetObjectMetadataAsync(new GetObjectMetadataRequest{BucketName=source.Options.Bucket,Key=key},ct);
            return Results.Conflict("Source original still exists.");
        }
        catch(AmazonS3Exception ex) when(ex.StatusCode==System.Net.HttpStatusCode.NotFound) { /* Missing object is already deleted; cleanup is idempotent. */ }
        move.Status="Released"; move.SourceReleasedUtc=DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
        return Results.NoContent();
    }
}
