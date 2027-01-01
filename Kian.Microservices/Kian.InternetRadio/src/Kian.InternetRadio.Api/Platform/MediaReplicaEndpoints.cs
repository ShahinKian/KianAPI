using System.Security.Claims;
using Kian.InternetRadio.Api.Platform.Infrastructure;
using Kian.InternetRadio.Api.Tenancy;
using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Api.Platform;

public static class MediaReplicaEndpoints
{
    // Match the maximum original upload size.
    public const long MaxCopyBytes=20L*1024*1024*1024;
    public static void Map(WebApplication app)
    {
        var g=app.MapGroup("/api/v1/tenants/{tenant:guid}/media-replicas")
            .RequireAuthorization("PlatformAdmin").RequireRateLimiting("tenant-api");
        g.MapGet("/",List);
        g.MapPost("/assets/{asset:guid}",Queue);
        g.MapPost("/{id:guid}/retry",Retry);
        g.MapGet("/{id:guid}/recovery-url",RecoveryUrl);
    }
    private static Task<bool> Allowed(TenantAccess access,ClaimsPrincipal user,Guid tenant,CancellationToken ct)=>
        access.Companies(user).AnyAsync(x=>x.PublicId==tenant,ct);
    public sealed record Request(string DestinationCode);
    private static async Task<IResult> Queue(Guid tenant,Guid asset,Request input,MediaAssetDbContext db,
        MediaStorageRouter router,MediaStorageQuota quota,TenantAccess access,ClaimsPrincipal user,CancellationToken ct)
    {
        if(!await Allowed(access,user,tenant,ct)) return Results.NotFound();
        if(string.IsNullOrWhiteSpace(input.DestinationCode) || !router.Contains(input.DestinationCode) ||
            !long.TryParse(user.FindFirst(ClaimTypes.NameIdentifier)?.Value, System.Globalization.CultureInfo.InvariantCulture,out var actor)) return Results.BadRequest();
        var limit=await quota.LimitAsync(tenant,ct);
        await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
        var row=await db.Assets.SingleOrDefaultAsync(x=>x.TenantId==tenant && x.Id==asset && x.Status=="Ready",ct);
        if(row is null) return Results.NotFound();
        if(row.SizeBytes<=0 || row.SizeBytes>MaxCopyBytes || row.Sha256 is not {Length:64} ||
            !row.Sha256.All(char.IsAsciiHexDigit) || !string.Equals(row.StorageKey, MultipartMediaStore.Key(tenant,asset), StringComparison.Ordinal) ||
            string.Equals(row.StorageLocationCode, input.DestinationCode, StringComparison.Ordinal) || row.ReprocessRequested || row.ProcessingLeaseId!=null)
            return Results.Conflict("Asset is not eligible for replica creation.");
        if(await db.Relocations.AnyAsync(x=>x.TenantId==tenant && x.AssetId==asset && x.Status=="PendingVerification",ct))
            return Results.Conflict("Relocation is pending.");
        var existing=await db.Replicas.AsNoTracking().SingleOrDefaultAsync(x=>x.TenantId==tenant && x.AssetId==asset &&
            x.DestinationCode==input.DestinationCode,ct);
        if(existing is not null) return Results.Ok(existing);
        if(!await quota.CanReserveAsync(db,tenant,row.SizeBytes,limit,ct) ||
            !await StorageRegionPolicy.AllowsAsync(db,tenant,input.DestinationCode,ct) ||
            !await StorageAdmission.FitsAsync(db,input.DestinationCode,row.SizeBytes,ct))
            return Results.Conflict("Insufficient destination capacity or tenant quota.");
        if(!await StorageRegionPolicy.AllowsAsync(db,tenant,row.StorageLocationCode,ct))return Results.Conflict("Storage country not permitted.");
        var copy=new MediaReplica { TenantId=tenant,AssetId=asset,SourceCode=row.StorageLocationCode,
            DestinationCode=input.DestinationCode,Sha256=row.Sha256,SizeBytes=row.SizeBytes,CreatedBy=actor,CreatedUtc=DateTimeOffset.UtcNow };
        db.Replicas.Add(copy); await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
        return Results.Accepted(value:copy);
    }
    private static async Task<IResult> List(Guid tenant,MediaAssetDbContext db,TenantAccess access,ClaimsPrincipal user,
        CancellationToken ct,int page=1,int size=25)
    {
        if(!await Allowed(access,user,tenant,ct)) return Results.NotFound();
        if(page is <1 or >100000 || size is <1 or >100) return Results.BadRequest();
        return Results.Ok(await db.Replicas.AsNoTracking().Where(x=>x.TenantId==tenant)
            .OrderByDescending(x=>x.CreatedUtc).ThenBy(x=>x.Id).Skip((page-1)*size).Take(size).ToListAsync(ct));
    }
    // Recovery download is deliberately administrator-only, not a playback failover path.
    private static async Task<IResult> RecoveryUrl(Guid tenant,Guid id,MediaAssetDbContext db,MediaStorageRouter router,
        TenantAccess access,ClaimsPrincipal user,HttpContext http,IConfiguration config,CancellationToken ct)
    {
        if(!await Allowed(access,user,tenant,ct)) return Results.NotFound();
        var copy=await db.Replicas.AsNoTracking().SingleOrDefaultAsync(x=>x.TenantId==tenant && x.Id==id && x.Status=="Verified",ct);
        if(copy is null) return Results.NotFound();
        if(await db.ReplicaDisposals.AnyAsync(x=>x.TenantId==tenant && x.Kind=="Original" && x.ReplicaId==id && x.Status=="Held",ct)) return Results.StatusCode(410);
        var asset=await db.Assets.AsNoTracking().SingleOrDefaultAsync(x=>x.TenantId==tenant && x.Id==copy.AssetId &&
            x.Status=="Ready" && x.Sha256==copy.Sha256 && x.SizeBytes==copy.SizeBytes,ct);
        if(asset is null) return Results.Conflict("Replica no longer matches the asset.");
        if(asset.ContentType.StartsWith("video/",StringComparison.Ordinal) &&
            await db.WatermarkPolicies.AnyAsync(x=>x.TenantId==tenant && x.Enabled,ct))
            return Results.Conflict("Original download blocked by watermark policy.");
        if(!await StorageRegionPolicy.AllowsAsync(db,tenant,copy.DestinationCode,ct))return Results.NotFound();
        var target=router.Resolve(copy.DestinationCode);
        var key=MediaReplicaWorker.Key(copy);
        try
        {
            var metadata=await target.Client.GetObjectMetadataAsync(new Amazon.S3.Model.GetObjectMetadataRequest
                { BucketName=target.Options.Bucket,Key=key },ct);
            if(metadata.ContentLength!=copy.SizeBytes) return Results.Conflict("Replica size mismatch.");
            if(metadata.StorageClass?.Value is "GLACIER" or "DEEP_ARCHIVE")
            {
                var until=DateTimeOffset.UtcNow.AddMinutes(3);
                if(!config.GetValue<bool>("MediaMaintenance:ColdRestoreEnabled") ||
                    !await db.ColdRestores.AnyAsync(x=>x.TenantId==tenant && x.ReplicaId==id && x.Status=="Available" &&
                        x.AvailableUntilUtc>until && x.Sha256==copy.Sha256 && x.SizeBytes==copy.SizeBytes,ct) ||
                    metadata.RestoreInProgress==true || metadata.RestoreExpiration is not DateTime expiry || expiry.ToUniversalTime()<=until.UtcDateTime)
                    return Results.Conflict("Cold archive requires a verified restore.");
            }
        }
        catch(Amazon.S3.AmazonS3Exception ex) when(ex.StatusCode==System.Net.HttpStatusCode.NotFound) { return Results.NotFound(); }
        http.Response.Headers.CacheControl="private, no-store";
        var url=await target.Client.GetPreSignedURLAsync(new Amazon.S3.Model.GetPreSignedUrlRequest
        { BucketName=target.Options.Bucket,Key=key,Verb=Amazon.S3.HttpVerb.GET,Expires=DateTime.UtcNow.AddMinutes(2) });
        return Results.Ok(new { url,expiresInSeconds=120,copy.Sha256,copy.VerifiedUtc });
    }
    public sealed record RetryRequest(byte[] RowVersion);
    private static async Task<IResult> Retry(Guid tenant,Guid id,RetryRequest input,MediaAssetDbContext db,
        TenantAccess access,ClaimsPrincipal user,CancellationToken ct)
    {
        if(!await Allowed(access,user,tenant,ct)) return Results.NotFound();
        var row=await db.Replicas.SingleOrDefaultAsync(x=>x.TenantId==tenant && x.Id==id,ct);
        if(row is null) return Results.NotFound();
        if(!string.Equals(row.Status, "Failed", StringComparison.Ordinal) || row.LeaseId!=null || await db.ReplicaDisposals.AnyAsync(x=>x.TenantId==tenant && x.Kind=="Original" && x.ReplicaId==id && x.Status=="Held",ct) || input.RowVersion is null || !row.RowVersion.SequenceEqual(input.RowVersion))
            return Results.Conflict();
        row.Status="Queued"; row.Attempts=0; row.Error=null;
        try { await db.SaveChangesAsync(ct); } catch(DbUpdateConcurrencyException) { return Results.Conflict(); }
        return Results.Accepted(value:row);
    }
}
