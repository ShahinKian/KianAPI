using System.Security.Claims;
using System.Text.Json;
using Kian.InternetRadio.Api.Platform.Infrastructure;
using Kian.InternetRadio.Api.Tenancy;
using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Api.Platform;

public static class MultipartMediaEndpoints
{
    private const long PartSize = 16L * 1024 * 1024;
    private const long MaxSize = 20L * 1024 * 1024 * 1024;
    private static readonly HashSet<string> Types = new(StringComparer.OrdinalIgnoreCase)
    { "audio/mpeg","audio/mp4","audio/wav","video/mp4","video/webm","image/jpeg","image/png","image/webp" };

    public static void Map(WebApplication app)
    {
        var g = app.MapGroup("/api/v1/tenants/{tenant:guid}/media-assets/multipart").RequireAuthorization().RequireRateLimiting("tenant-api");
        g.MapPost("/contents/{content:guid}",Start);
        g.MapGet("/{asset:guid}",Status);
        g.MapPost("/{asset:guid}/parts/{number:int}",SignPart);
        g.MapPost("/{asset:guid}/complete",Complete);
        g.MapDelete("/{asset:guid}",Abort);
    }

    private static long Actor(ClaimsPrincipal user) =>
        long.TryParse(user.FindFirst(ClaimTypes.NameIdentifier)?.Value, System.Globalization.CultureInfo.InvariantCulture,out var id) ? id : 0;
    private static Task<bool> Allowed(TenantPermissionService permissions, ClaimsPrincipal user, Guid tenant, CancellationToken ct) =>
        permissions.AllowsAsync(user,tenant,TenantPermissions.MediaUpload,null,ct);
    private static int Count(long size) => checked((int)((size+PartSize-1)/PartSize));

    public sealed record StartRequest(string Name,string ContentType,long SizeBytes);
    private static async Task<IResult> Start(Guid tenant, Guid content, StartRequest input, MediaAssetDbContext db,
        LibraryDbContext library, MediaStorageRouter router, MediaStorageQuota quota, IConfiguration configuration, TenantPermissionService permissions, ClaimsPrincipal user, CancellationToken ct)
    {
        if (!await Allowed(permissions,user,tenant,ct)) return Results.NotFound();
        if (input.SizeBytes <= 20*1024*1024 || input.SizeBytes > MaxSize || string.IsNullOrWhiteSpace(input.Name) ||
            input.Name.Length > 255 || input.Name.Contains('/') || input.Name.Contains('\\') ||
            input.ContentType is null || !Types.Contains(input.ContentType)) return Results.BadRequest();
        if (!await library.Contents.AnyAsync(x=>x.TenantId==tenant && x.Id==content && x.Status=="Draft",ct)) return Results.NotFound();
        var row = new MediaAsset { TenantId=tenant,ContentId=content,Name=input.Name,ContentType=input.ContentType.ToLowerInvariant(),
            SizeBytes=input.SizeBytes,Status="Pending",CreatedUtc=DateTimeOffset.UtcNow };
        row.StorageKey = MultipartMediaStore.Key(tenant,row.Id);
        var limit=await quota.LimitAsync(tenant,ct);
        await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
        if (!await quota.CanReserveAsync(db,tenant,row.SizeBytes,limit,ct))
            return Results.Conflict("Storage quota exceeded or no paid active subscription.");
        var location=await StorageAdmission.SelectAsync(db,router,tenant,row.SizeBytes,ct,configuration.GetValue<bool>("Storage:AutomaticPlacement"));
        if(location is null) return Results.Conflict("Storage location unavailable or full.");
        row.StorageLocationCode=location;
        var target=router.Resolve(row.StorageLocationCode);
        var store=new MultipartMediaStore(target.Client,target.Options);
        var uploadId = await store.StartAsync(tenant,row.Id,row.ContentType,ct);
        var upload = new MediaMultipartUpload { TenantId=tenant,AssetId=row.Id,UploadId=uploadId,PartSizeBytes=PartSize,
            CreatedBy=Actor(user),ExpiresUtc=DateTimeOffset.UtcNow.AddHours(24) };
        db.Assets.Add(row); db.MultipartUploads.Add(upload);
        try { await db.SaveChangesAsync(ct); await tx.CommitAsync(ct); }
        catch
        {
            try { await store.AbortAsync(tenant,row.Id,uploadId,CancellationToken.None); } catch { /* bucket lifecycle is final cleanup */ }
            throw;
        }
        return Results.Ok(new { assetId=row.Id,partSizeBytes=PartSize,partCount=Count(row.SizeBytes),upload.ExpiresUtc });
    }

    private static async Task<(MediaAsset? Asset,MediaMultipartUpload? Upload)> Load(Guid tenant, Guid asset,
        MediaAssetDbContext db, ClaimsPrincipal user,CancellationToken ct)
    {
        var upload = await db.MultipartUploads.SingleOrDefaultAsync(x=>x.TenantId==tenant && x.AssetId==asset &&
            x.CreatedBy==Actor(user) && x.ServerSourceSha256==null,ct);
        if (upload is null) return (null,null);
        var row=await db.Assets.SingleOrDefaultAsync(x=>x.TenantId==tenant && x.Id==asset && x.Status=="Pending",ct);
        return (row,upload);
    }

    private static async Task<IResult> Status(Guid tenant,Guid asset,MediaAssetDbContext db,MediaStorageRouter router,
        TenantPermissionService permissions,ClaimsPrincipal user,CancellationToken ct)
    {
        if (!await Allowed(permissions,user,tenant,ct)) return Results.NotFound();
        var (row,upload)=await Load(tenant,asset,db,user,ct);
        if (row is null || upload is null) return Results.NotFound();
        if(!await StorageRegionPolicy.AllowsAsync(db,tenant,row.StorageLocationCode,ct))return Results.Conflict("Storage country not permitted.");
        var target=router.Resolve(row.StorageLocationCode);
        var store=new MultipartMediaStore(target.Client,target.Options);
        if (upload.ExpiresUtc<=DateTimeOffset.UtcNow) return Results.StatusCode(410);
        if (await store.ObjectSizeAsync(tenant,asset,ct)==row.SizeBytes)
            return Results.Ok(new { assetId=asset,completedInStorage=true,upload.ExpiresUtc });
        var parts=await store.PartsAsync(tenant,asset,upload.UploadId,ct);
        return Results.Ok(new { assetId=asset,partSizeBytes=PartSize,partCount=Count(row.SizeBytes),parts,upload.ExpiresUtc });
    }

    private static async Task<IResult> SignPart(Guid tenant,Guid asset,int number,MediaAssetDbContext db,MediaStorageRouter router,
        TenantPermissionService permissions,ClaimsPrincipal user,CancellationToken ct)
    {
        if (!await Allowed(permissions,user,tenant,ct)) return Results.NotFound();
        var (row,upload)=await Load(tenant,asset,db,user,ct);
        if (row is null || upload is null) return Results.NotFound();
        if(!await StorageRegionPolicy.AllowsAsync(db,tenant,row.StorageLocationCode,ct))return Results.Conflict("Storage country not permitted.");
        var target=router.Resolve(row.StorageLocationCode);
        var store=new MultipartMediaStore(target.Client,target.Options);
        if (upload.ExpiresUtc<=DateTimeOffset.UtcNow.AddMinutes(5)) return Results.StatusCode(410);
        if (number<1 || number>Count(row.SizeBytes)) return Results.BadRequest();
        return Results.Ok(new { url=store.PartUrl(tenant,asset,upload.UploadId,number),expiresInSeconds=300,
            expectedBytes=Math.Min(PartSize,row.SizeBytes-(number-1)*PartSize) });
    }

    private static async Task<IResult> Complete(Guid tenant,Guid asset,MediaAssetDbContext db,LibraryDbContext library,
        MediaStorageRouter router,TenantPermissionService permissions,ClaimsPrincipal user,CancellationToken ct)
    {
        if (!await Allowed(permissions,user,tenant,ct)) return Results.NotFound();
        await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
        var (row,upload)=await Load(tenant,asset,db,user,ct);
        if (row is null || upload is null) return Results.NotFound();
        if(!await StorageRegionPolicy.AllowsAsync(db,tenant,row.StorageLocationCode,ct))return Results.Conflict("Storage country not permitted.");
        var target=router.Resolve(row.StorageLocationCode);
        var store=new MultipartMediaStore(target.Client,target.Options);
        if (!await library.Contents.AnyAsync(x=>x.TenantId==tenant && x.Id==row.ContentId && x.Status=="Draft",ct)) return Results.Conflict();
        var size=await store.ObjectSizeAsync(tenant,asset,ct);
        if (size is null)
        {
            if (upload.ExpiresUtc<=DateTimeOffset.UtcNow) return Results.StatusCode(410);
            var parts=(await store.PartsAsync(tenant,asset,upload.UploadId,ct)).OrderBy(x=>x.Number).ToList();
            if (parts.Count!=Count(row.SizeBytes) || parts.Where((p,i)=>p.Number!=i+1 ||
                p.Size!=Math.Min(PartSize,row.SizeBytes-i*PartSize)).Any()) return Results.Conflict("Incomplete or invalid part sizes.");
            await store.CompleteAsync(tenant,asset,upload.UploadId,parts,ct);
            size=await store.ObjectSizeAsync(tenant,asset,ct);
        }
        if (size!=row.SizeBytes) return Results.Conflict("Object size mismatch.");
        row.Status="Uploaded";
        var now=DateTimeOffset.UtcNow;
        db.Outbox.Add(new MediaOutbox { TenantId=tenant,Type="media.uploaded",CreatedUtc=now,NextAttemptUtc=now,
            Payload=JsonSerializer.Serialize(new { assetId=asset,contentId=row.ContentId,row.StorageKey }) });
        db.MultipartUploads.Remove(upload);
        await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
        return Results.Ok(new { assetId=asset,row.Status });
    }

    private static async Task<IResult> Abort(Guid tenant,Guid asset,MediaAssetDbContext db,MediaStorageRouter router,
        TenantPermissionService permissions,ClaimsPrincipal user,CancellationToken ct)
    {
        if (!await Allowed(permissions,user,tenant,ct)) return Results.NotFound();
        await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
        var (row,upload)=await Load(tenant,asset,db,user,ct);
        if (row is null || upload is null) return Results.NotFound();
        var target=router.Resolve(row.StorageLocationCode);
        var store=new MultipartMediaStore(target.Client,target.Options);
        if (await store.ObjectSizeAsync(tenant,asset,ct) is not null) return Results.Conflict("Object completed; retry completion.");
        try { await store.AbortAsync(tenant,asset,upload.UploadId,ct); }
        catch (Amazon.S3.AmazonS3Exception ex) when (string.Equals(ex.ErrorCode, "NoSuchUpload", StringComparison.Ordinal)) { /* Already aborted or completed; cleanup is idempotent. */ }
        row.Status="Rejected"; db.MultipartUploads.Remove(upload);
        await db.SaveChangesAsync(ct); await tx.CommitAsync(ct); return Results.NoContent();
    }
}
