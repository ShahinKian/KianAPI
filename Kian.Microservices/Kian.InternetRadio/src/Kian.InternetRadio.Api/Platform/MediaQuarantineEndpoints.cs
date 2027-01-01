using System.Security.Claims;
using Amazon.S3;
using Amazon.S3.Model;
using Kian.InternetRadio.Api.Platform.Infrastructure;
using Kian.InternetRadio.Api.Tenancy;
using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Api.Platform;

public static class MediaQuarantineEndpoints
{
    public static void Map(WebApplication app)
    {
        var g=app.MapGroup("/api/v1/tenants/{tenant:guid}/media-quarantine")
            .RequireAuthorization("PlatformAdmin").RequireRateLimiting("tenant-api");
        g.MapGet("/",List);
        g.MapPost("/",Hold);
        g.MapPost("/{id:guid}/release",Release);
        g.MapPost("/{id:guid}/confirm-absence",ConfirmAbsence);
    }

    private static long Actor(ClaimsPrincipal user) =>
        long.TryParse(user.FindFirst(ClaimTypes.NameIdentifier)?.Value, System.Globalization.CultureInfo.InvariantCulture,out var id)?id:0;

    private static Task<bool> Allowed(TenantAccess access,ClaimsPrincipal user,Guid tenant,CancellationToken ct) =>
        access.Companies(user).AnyAsync(x=>x.PublicId==tenant,ct);

    private static async Task<IResult> List(Guid tenant,MediaAssetDbContext db,TenantAccess access,
        ClaimsPrincipal user,CancellationToken ct,int page=1,int size=25)
    {
        if (!await Allowed(access,user,tenant,ct)) return Results.NotFound();
        if (page is <1 or >100000 || size is <1 or >100) return Results.BadRequest();
        return Results.Ok(await db.Quarantine.AsNoTracking().Where(x=>x.TenantId==tenant)
            .OrderByDescending(x=>x.CreatedUtc).ThenBy(x=>x.Id).Skip((page-1)*size).Take(size).ToListAsync(ct));
    }

    public sealed record HoldRequest(Guid AssetId,string ObjectKey,string StorageLocationCode="primary");
    private static async Task<IResult> Hold(Guid tenant,HoldRequest input,MediaAssetDbContext db,
        MediaStorageRouter router,TenantAccess access,ClaimsPrincipal user,CancellationToken ct)
    {
        if (!await Allowed(access,user,tenant,ct)) return Results.NotFound();
        if(string.IsNullOrWhiteSpace(input.StorageLocationCode) || !router.Contains(input.StorageLocationCode) ||
            !await db.StorageLocations.AnyAsync(x=>x.Code==input.StorageLocationCode,ct)) return Results.BadRequest();
        var (storage,options)=router.Resolve(input.StorageLocationCode);
        var prefix=$"tenants/{tenant:D}/assets/{input.AssetId:D}/";
        if (input.AssetId==Guid.Empty || string.IsNullOrWhiteSpace(input.ObjectKey) || input.ObjectKey.Length>500 ||
            !input.ObjectKey.StartsWith(prefix,StringComparison.Ordinal) || input.ObjectKey.Length==prefix.Length ||
            input.ObjectKey.Contains("..",StringComparison.Ordinal) || input.ObjectKey.Contains('\\')) return Results.BadRequest();
        await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
        // Initial quarantine is deliberately restricted to objects with no asset record.
        if (await db.Assets.AnyAsync(x=>x.TenantId==tenant && x.Id==input.AssetId,ct)) return Results.Conflict("Asset exists.");
        if (await db.Quarantine.AnyAsync(x=>x.TenantId==tenant && x.ObjectKey==input.ObjectKey && x.StorageLocationCode==input.StorageLocationCode && x.Status=="Held",ct))
            return Results.Conflict();
        GetObjectMetadataResponse metadata;
        try { metadata=await storage.GetObjectMetadataAsync(new GetObjectMetadataRequest
            { BucketName=options.Bucket,Key=input.ObjectKey },ct); }
        catch (AmazonS3Exception ex) when (ex.StatusCode==System.Net.HttpStatusCode.NotFound) { return Results.NotFound(); }
        if (string.IsNullOrWhiteSpace(metadata.ETag) || metadata.ETag.Length>200) return Results.Conflict();
        var now=DateTimeOffset.UtcNow;
        var row=new MediaQuarantine { TenantId=tenant,AssetId=input.AssetId,ObjectKey=input.ObjectKey,StorageLocationCode=input.StorageLocationCode,
            ETag=metadata.ETag,SizeBytes=metadata.ContentLength,CreatedUtc=now,EligibleUtc=now.AddDays(7),CreatedBy=Actor(user) };
        db.Quarantine.Add(row);
        await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
        return Results.Ok(row);
    }

    // Destructive operations are deliberately performed by a storage administrator
    // during an exclusive maintenance window, not by the publicly reachable API.
    // Confirm absence reconciles the journal only after HEAD returns a definitive 404.
    private static async Task<IResult> ConfirmAbsence(Guid tenant,Guid id,ReleaseRequest input,
        MediaAssetDbContext db,MediaStorageRouter router,MediaReferenceCheck references,
        TenantAccess access,ClaimsPrincipal user,IConfiguration config,CancellationToken ct)
    {
        if (!await Allowed(access,user,tenant,ct)) return Results.NotFound();
        if (!config.GetValue<bool>("MediaMaintenance:ReconciliationEnabled")) return Results.StatusCode(503);
        await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
        var row=await db.Quarantine.SingleOrDefaultAsync(x=>x.TenantId==tenant && x.Id==id,ct);
        if (row is null) return Results.NotFound();
        if (!string.Equals(row.Status, "Held", StringComparison.Ordinal) || row.EligibleUtc>DateTimeOffset.UtcNow || input.RowVersion is null ||
            !row.RowVersion.SequenceEqual(input.RowVersion)) return Results.Conflict();
        if (await db.Assets.AnyAsync(x=>x.TenantId==tenant && x.Id==row.AssetId,ct) ||
            !await references.IsUnreferencedAsync(tenant,row.AssetId,row.ObjectKey,ct)) return Results.Conflict("Reference exists or cannot be verified.");
        var (storage,options)=router.Resolve(row.StorageLocationCode);
        try
        {
            await storage.GetObjectMetadataAsync(new GetObjectMetadataRequest
            { BucketName=options.Bucket,Key=row.ObjectKey },ct);
            return Results.Conflict("Object still exists.");
        }
        catch (AmazonS3Exception ex) when (ex.StatusCode==System.Net.HttpStatusCode.NotFound) { /* Missing object is already deleted; cleanup is idempotent. */ }
        row.Status="Deleted"; row.ResolvedUtc=DateTimeOffset.UtcNow; row.ResolvedBy=Actor(user);
        await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
        return Results.NoContent();
    }

    public sealed record ReleaseRequest(byte[] RowVersion);
    private static async Task<IResult> Release(Guid tenant,Guid id,ReleaseRequest input,MediaAssetDbContext db,
        TenantAccess access,ClaimsPrincipal user,CancellationToken ct)
    {
        if (!await Allowed(access,user,tenant,ct)) return Results.NotFound();
        var row=await db.Quarantine.SingleOrDefaultAsync(x=>x.TenantId==tenant && x.Id==id,ct);
        if (row is null) return Results.NotFound();
        if (!string.Equals(row.Status, "Held", StringComparison.Ordinal) || input.RowVersion is null || !row.RowVersion.SequenceEqual(input.RowVersion)) return Results.Conflict();
        row.Status="Released"; row.ResolvedUtc=DateTimeOffset.UtcNow; row.ResolvedBy=Actor(user);
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException) { return Results.Conflict(); }
        return Results.NoContent();
    }
}
