using System.Security.Claims;
using System.Text.Json;
using Kian.InternetRadio.Api.Tenancy;
using Kian.InternetRadio.Api.Platform.Infrastructure;
using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Api.Platform;

public static class MediaAssetEndpoints
{
    private static readonly HashSet<string> AllowedTypes = new(StringComparer.OrdinalIgnoreCase)
        { "audio/mpeg", "audio/mp4", "audio/wav", "video/mp4", "video/webm", "image/jpeg", "image/png", "image/webp" };

    public static void Map(WebApplication app)
    {
        var g = app.MapGroup("/api/v1/tenants/{tenant:guid}/media-assets").RequireAuthorization().RequireRateLimiting("tenant-api");
        g.MapPost("/contents/{content:guid}", Upload).DisableAntiforgery();
        g.MapGet("/{asset:guid}/read-url", ReadUrl);
    }

    private static async Task<IResult> Upload(Guid tenant, Guid content, IFormFile file, MediaAssetDbContext db,
        LibraryDbContext library, MediaStorageRouter router, MediaStorageQuota quota, IConfiguration configuration, TenantPermissionService permissions, ClaimsPrincipal user, CancellationToken ct)
    {
        if (!await permissions.AllowsAsync(user, tenant, TenantPermissions.MediaUpload, null, ct) ||
            !await library.Contents.AnyAsync(x => x.TenantId == tenant && x.Id == content && x.Status == "Draft", ct)) return Results.NotFound();
        if (file.Length <= 0 || file.Length > 20 * 1024 * 1024 || !AllowedTypes.Contains(file.ContentType) ||
            string.IsNullOrWhiteSpace(file.FileName)) return Results.BadRequest();
        var name = Path.GetFileName(file.FileName);
        var mediaType = file.ContentType.ToLowerInvariant();
        if (name.Length > 255) return Results.BadRequest();
        await using var stream = file.OpenReadStream();
        return await UploadStream(tenant,content,Guid.NewGuid(),name,mediaType,file.Length,stream,db,library,router,quota,configuration,permissions,user,ct);
    }

    internal static async Task<IResult> UploadStream(Guid tenant,Guid content,Guid assetId,string name,string mediaType,long length,Stream stream,
        MediaAssetDbContext db,LibraryDbContext library,MediaStorageRouter router,MediaStorageQuota quota,IConfiguration configuration,
        TenantPermissionService permissions,ClaimsPrincipal user,CancellationToken ct,long maxLength=20*1024*1024,string? sourceSha256=null,bool serverMultipart=false,Func<CancellationToken,Task<bool>>? stillAllowed=null)
    {
        if(!await permissions.AllowsAsync(user,tenant,TenantPermissions.MediaUpload,null,ct) ||
            !await library.Contents.AnyAsync(x=>x.TenantId==tenant && x.Id==content && x.Status=="Draft",ct))return Results.NotFound();
        if(length<=0 || length>maxLength || maxLength>ClassroomCaptureImport.StreamingLimit || !AllowedTypes.Contains(mediaType) || string.IsNullOrWhiteSpace(name) || name.Length>255)return Results.BadRequest();
        if(serverMultipart && configuration.GetValue<bool>("Learning:Interactive:CaptureDurableMultipartEnabled") && sourceSha256 is not null)
            return await DurableCaptureMultipart.Transfer(tenant,content,assetId,name,mediaType,length,stream,sourceSha256,db,library,router,quota,configuration,ct,stillAllowed:stillAllowed);
        if(stillAllowed is not null && !await stillAllowed(ct))return Results.NotFound();
        var row = new MediaAsset { Id=assetId,TenantId = tenant, ContentId = content, Name = name,
            SizeBytes = length, ContentType = mediaType, CreatedUtc = DateTimeOffset.UtcNow };
        var limit=await quota.LimitAsync(tenant,ct);
        await using (var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct))
        {
            if(await db.Assets.AnyAsync(x=>x.Id==assetId,ct))return Results.Conflict("Asset already exists.");
            if (!await quota.CanReserveAsync(db,tenant,row.SizeBytes,limit,ct))
                return Results.Conflict("Storage quota exceeded or no paid active subscription.");
            var location=await StorageAdmission.SelectAsync(db,router,tenant,row.SizeBytes,ct,configuration.GetValue<bool>("Storage:AutomaticPlacement"));
            if(location is null) return Results.Conflict("Storage location unavailable or full.");
            row.StorageLocationCode=location; row.StorageKey=MultipartMediaStore.Key(tenant,row.Id);
            db.Assets.Add(row);
            await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
        }
        var target=router.Resolve(row.StorageLocationCode);
        var storage=new S3MediaStore(target.Client,target.Options);
        if(serverMultipart)
        {
            if(sourceSha256 is null)throw new InvalidOperationException("Capture digest required.");
            await new MultipartMediaStore(target.Client,target.Options).UploadServerAsync(tenant,row.Id,mediaType,stream,length,ct);
        }
        else row.StorageKey = await storage.UploadAsync(tenant, row.Id, stream, mediaType, ct);
        if(sourceSha256 is not null)
        {
            // Verify stored bytes, not ETag (multipart/S3-compatible ETags need not be hashes).
            if(!await storage.VerifyAsync(tenant,row.Id,length,sourceSha256,ct))
                return Results.Conflict("Stored capture hash mismatch; reconciliation required.");
        }
        if(stillAllowed is not null && !await stillAllowed(ct))return Results.Conflict("Capture authorization changed; reconciliation required.");
        // Upload is not publication. A trusted media processor must validate and mark Ready.
        row.Status = "Uploaded";
        var now = DateTimeOffset.UtcNow;
        db.Outbox.Add(new MediaOutbox { TenantId = tenant, Type = "media.uploaded", CreatedUtc = now,
            NextAttemptUtc = now, Payload = JsonSerializer.Serialize(new { assetId = row.Id, contentId = content, row.StorageKey }) });
        await db.SaveChangesAsync(ct);
        return Results.Ok(new { row.Id, row.Status });
    }

    private static async Task<IResult> ReadUrl(Guid tenant, Guid asset, MediaAssetDbContext db,
        LibraryDbContext library, MediaStorageRouter router, TenantAccess access, ClaimsPrincipal user, CancellationToken ct, Guid sessionId,IConfiguration configuration,HttpContext http)
    {
        http.Response.Headers.CacheControl="private, no-store";
        if (!await access.Companies(user).AnyAsync(x => x.PublicId == tenant, ct)) return Results.NotFound();
        var row = await db.Assets.AsNoTracking().SingleOrDefaultAsync(x => x.TenantId == tenant && x.Id == asset && x.Status == "Ready", ct);
        if (row is null || !long.TryParse(user.FindFirst(ClaimTypes.NameIdentifier)?.Value, System.Globalization.CultureInfo.InvariantCulture, out var uid)) return Results.NotFound();
        var session = await library.PlaybackSessions.AsNoTracking().SingleOrDefaultAsync(x => x.Id == sessionId &&
            x.TenantId == tenant && x.UserId == uid && x.ContentId == row.ContentId && x.AssetId == asset && x.EndedUtc == null &&
            x.ExpiresUtc > DateTimeOffset.UtcNow, ct);
        if (session is null) return Results.NotFound();
        if(await DrmProtection.IsRequiredAsync(library,tenant,ct)) return Results.StatusCode(410);
        if(session.DrmPackageId!=null || session.HlsKeyVersion!=null || session.EmbeddedWatermarkRequired || HlsSessionEncryption.Enabled(configuration)) return Results.Conflict("Original delivery disabled by HLS protection.");
        if(string.Equals(session.MediaKind, "Video", StringComparison.Ordinal) && await library.PlaybackWatermarkPolicies.AnyAsync(x=>x.TenantId==tenant && x.Enabled,ct))
            return Results.Conflict("Original download blocked by playback watermark policy.");
        var centers = await access.Centers(user, tenant).Select(x => x.PublicId).ToListAsync(ct);
        if (!centers.Contains(session.CenterId)) return Results.NotFound();
        var now = DateTimeOffset.UtcNow;
        if (!await PlaybackAccess.EntitledAsync(library,tenant,row.ContentId,uid,now,ct) || !await PlaybackAccess.IsPublishedAsync(library,tenant,session.CenterId,row.ContentId,now,ct)) return Results.NotFound();
        if (row.ContentType.StartsWith("video/",StringComparison.Ordinal) &&
            await db.WatermarkPolicies.AnyAsync(x=>x.TenantId==tenant && x.Enabled,ct))
            return Results.Conflict("Original video delivery is disabled by watermark policy.");
        if(!await StorageRegionPolicy.AllowsAsync(db,tenant,row.StorageLocationCode,ct))return Results.NotFound();
        if(!await PlaybackAdmission.DeliveryAllowedAsync(library,http,configuration,tenant,DateTimeOffset.UtcNow,ct))return Results.StatusCode(403);
        if(!await library.PlaybackSessions.AnyAsync(x=>x.TenantId==tenant && x.Id==sessionId && x.UserId==uid && x.EndedUtc==null && x.ExpiresUtc>DateTimeOffset.UtcNow,ct) ||
            !await PlaybackAccess.EntitledAsync(library,tenant,row.ContentId,uid,DateTimeOffset.UtcNow,ct) ||
            !await PlaybackAccess.IsPublishedAsync(library,tenant,session.CenterId,row.ContentId,DateTimeOffset.UtcNow,ct))return Results.StatusCode(410);
        var lifetime=(int)Math.Floor((session.ExpiresUtc-DateTimeOffset.UtcNow).TotalSeconds)-1;
        if(lifetime<1)return Results.StatusCode(410);
        lifetime=Math.Min(lifetime,120);
        var (client,options)=router.Resolve(row.StorageLocationCode);
        return Results.Ok(new { url = new S3MediaStore(client,options).CreateReadUrl(tenant,asset,TimeSpan.FromSeconds(lifetime)),expiresInSeconds=lifetime });
    }
}
