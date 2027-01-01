using System.Security.Claims;
using Kian.InternetRadio.Api.Platform.Infrastructure;
using Kian.InternetRadio.Api.Tenancy;
using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Api.Platform;

public static class PlaybackEndpoints
{
    public static void Map(WebApplication app)
    {
        var g = app.MapGroup("/api/v1/tenants/{tenant:guid}/playback").RequireAuthorization().RequireRateLimiting("tenant-api");
        g.MapPost("/centers/{center:guid}/contents/{content:guid}/sessions", Start);
        g.MapPut("/sessions/{session:guid}/progress", Progress);
        g.MapPut("/sessions/{session:guid}/seek", Seek);
        g.MapPut("/sessions/{session:guid}/heartbeat", Heartbeat);
        g.MapDelete("/sessions/{session:guid}", End);
        PlaybackHistoryEndpoints.Map(g);
        PlaybackQualityEndpoints.Map(g);
    }

    private static long Uid(ClaimsPrincipal user) =>
        long.TryParse(user.FindFirst(ClaimTypes.NameIdentifier)?.Value, System.Globalization.CultureInfo.InvariantCulture, out var uid) ? uid : 0;

    private static Task<bool> Published(LibraryDbContext db, Guid tenant, Guid center, Guid content, DateTimeOffset now, CancellationToken ct) =>
        PlaybackAccess.IsPublishedAsync(db,tenant,center,content,now,ct);

    private static async Task<IResult> Start(Guid tenant, Guid center, Guid content, LibraryDbContext db,
        TenantAccess access, ClaimsPrincipal user, HttpContext http, CancellationToken ct, Guid? assetId = null, Guid? learningCourseId = null, Guid? learningLessonId = null)
    {
        var uid = Uid(user);
        if (uid <= 0 || !await access.Centers(user, tenant).AnyAsync(x => x.PublicId == center, ct)) return Results.NotFound();
        var now = DateTimeOffset.UtcNow;
        var configuration=http.RequestServices.GetRequiredService<IConfiguration>();
        var country=PlaybackAccess.Region(http,configuration);
        if((learningCourseId is not null || learningLessonId is not null) && !configuration.GetValue<bool>("Storage:HlsSegmentProxyEnabled"))return Results.StatusCode(503);
        if(!await LearningPlaybackAccess.AllowedAsync(http,tenant,center,content,uid,learningCourseId,learningLessonId,now,ct))return Results.NotFound();
        var item = await db.Contents.AsNoTracking().SingleOrDefaultAsync(x => x.TenantId == tenant &&
            x.Id == content && x.Status == "Published", ct);
        if (item is null ||
            item.MediaKind is not ("Audio" or "Video") || !await PlaybackAccess.IsPublishedAsync(db,tenant,center,content,now,ct,country)) return Results.NotFound();
        var media = http.RequestServices.GetService<MediaAssetDbContext>();
        if (media is null) return Results.StatusCode(503);
        var assets=await FindAssetsAsync(media,tenant,content,item.MediaKind,assetId,ct);
        if (assets.Count == 0) return Results.NotFound();
        if (assets.Count > 1) return Results.Conflict("Select a media asset explicitly.");
        var selected = assets[0];
        var variant=await media.Variants.AsNoTracking().SingleOrDefaultAsync(v=>v.TenantId==tenant && v.AssetId==selected.Id && v.Format=="HLS" && v.IsActive,ct);
        if(variant is null) return Results.Conflict("No active HLS variant.");
        if(await media.VariantDisposals.AnyAsync(x=>x.TenantId==tenant && x.VariantId==variant.Id && x.Status=="Held",ct) ||
            !await StorageRegionPolicy.AllowsAsync(media,tenant,variant.StorageLocationCode,ct))return Results.StatusCode(410);
        if(string.Equals(item.MediaKind, "Video", StringComparison.Ordinal) && await media.WatermarkPolicies.AnyAsync(x=>x.TenantId==tenant && x.Enabled && (variant.WatermarkRevision==null || x.Revision!=variant.WatermarkRevision),ct))return Results.Conflict("Video requires watermark reprocessing.");
        try
        {
            return await AdmitPlaybackAsync(tenant,center,content,uid,learningCourseId,learningLessonId,db,media,http,configuration,country,selected,variant,item.MediaKind,ct);
        }
        catch(Exception ex) when(!ct.IsCancellationRequested && PlaybackAdmission.IsContention(ex))
        { return Results.Conflict("Playback admission busy; retry."); }
    }

    public sealed record ProgressRequest(int PositionSeconds);
    private static async Task<IResult> Progress(Guid tenant, Guid session, ProgressRequest input, LibraryDbContext db,
        TenantAccess access, ClaimsPrincipal user, IConfiguration configuration,HttpContext http, CancellationToken ct)
    {
        http.Response.Headers.CacheControl="private, no-store";
        var now = DateTimeOffset.UtcNow; var uid = Uid(user);
        var row = await db.PlaybackSessions.SingleOrDefaultAsync(x => x.TenantId == tenant && x.Id == session &&
            x.UserId == uid && x.EndedUtc == null && x.ExpiresUtc > now, ct);
        if (uid <= 0 || row is null || !await access.Centers(user, tenant).AnyAsync(x => x.PublicId == row.CenterId, ct) ||
            !(row.DrmPackageId is not null ? await Published(db,tenant,row.CenterId,row.ContentId,now,ct) :
                await PlaybackAccess.HlsAuthorizedAsync(db,row,http,configuration,now,ct)) ||
            !await db.Contents.AnyAsync(x => x.TenantId == tenant && x.Id == row.ContentId && x.Status == "Published", ct)) return Results.NotFound();
        var guard=await RenewalGuardAsync(db,row,configuration,http,ct);
        if(guard is not null)return guard;
        // Only forward continuous progress earns credit; no credit for seek or pause.
        var elapsed=Math.Max(0,(long)Math.Floor((now-row.LastSeenUtc).TotalSeconds));
        var delta=(long)input.PositionSeconds-row.PositionSeconds;
        if(delta<0 || input.PositionSeconds>row.DurationSeconds || delta>elapsed+2)return Results.BadRequest();
        if(row.ExpiresUtc<=DateTimeOffset.UtcNow)return Results.StatusCode(410);
        row.CreditedPlaybackSeconds+=Math.Min(delta,elapsed);
        row.PositionSeconds=input.PositionSeconds;row.PositionUpdatedUtc=now;row.LastSeenUtc=now;row.ExpiresUtc=now.AddMinutes(2);
        try{await db.SaveChangesAsync(ct);}catch(DbUpdateConcurrencyException){return Results.Conflict();}
        return Results.Ok(new {row.PositionSeconds,row.ExpiresUtc,row.CreditedPlaybackSeconds});
    }

    private static async Task<IResult> Seek(Guid tenant,Guid session,ProgressRequest input,LibraryDbContext db,
        TenantAccess access,ClaimsPrincipal user,IConfiguration configuration,HttpContext http,CancellationToken ct)
    {
        http.Response.Headers.CacheControl="private, no-store";
        var uid=Uid(user);var now=DateTimeOffset.UtcNow;
        if(uid<=0)return Results.NotFound();
        var row=await db.PlaybackSessions.SingleOrDefaultAsync(x=>x.TenantId==tenant && x.Id==session &&
            x.UserId==uid && x.EndedUtc==null && x.ExpiresUtc>now,ct);
        if(row is null || !await access.Centers(user,tenant).AnyAsync(x=>x.PublicId==row.CenterId,ct) ||
            !(row.DrmPackageId is not null?await Published(db,tenant,row.CenterId,row.ContentId,now,ct):
                await PlaybackAccess.HlsAuthorizedAsync(db,row,http,configuration,now,ct)))return Results.NotFound();
        if(input.PositionSeconds<0 || input.PositionSeconds>row.DurationSeconds)return Results.BadRequest();
        var guard=await RenewalGuardAsync(db,row,configuration,http,ct);
        if(guard is not null)return guard;
        if(row.ExpiresUtc<=DateTimeOffset.UtcNow)return Results.StatusCode(410);
        row.PositionSeconds=input.PositionSeconds;row.PositionUpdatedUtc=now;row.LastSeenUtc=now;row.ExpiresUtc=now.AddMinutes(2);
        try{await db.SaveChangesAsync(ct);}catch(DbUpdateConcurrencyException){return Results.Conflict();}
        return Results.Ok(new {row.PositionSeconds,row.ExpiresUtc,row.CreditedPlaybackSeconds});
    }

    // Heartbeat renews access without crediting playback position.
    private static async Task<IResult> Heartbeat(Guid tenant,Guid session,LibraryDbContext db,
        TenantAccess access,ClaimsPrincipal user,IConfiguration configuration,HttpContext http,CancellationToken ct)
    {
        http.Response.Headers.CacheControl="private, no-store";
        var uid=Uid(user);var now=DateTimeOffset.UtcNow;
        if(uid<=0)return Results.NotFound();
        var row=await db.PlaybackSessions.SingleOrDefaultAsync(x=>x.TenantId==tenant && x.Id==session &&
            x.UserId==uid && x.EndedUtc==null && x.ExpiresUtc>now,ct);
        if(row is null || !await access.Centers(user,tenant).AnyAsync(x=>x.PublicId==row.CenterId,ct) ||
            !(row.DrmPackageId is not null?await Published(db,tenant,row.CenterId,row.ContentId,now,ct):
                await PlaybackAccess.HlsAuthorizedAsync(db,row,http,configuration,now,ct)))return Results.NotFound();
        var guard=await RenewalGuardAsync(db,row,configuration,http,ct);
        if(guard is not null)return guard;
        if(row.ExpiresUtc<=DateTimeOffset.UtcNow)return Results.StatusCode(410);
        row.ExpiresUtc=now.AddMinutes(2);
        // Reset the progress clock on a heartbeat; no accumulated pause credit.
        row.LastSeenUtc=now;
        try{await db.SaveChangesAsync(ct);}catch(DbUpdateConcurrencyException){return Results.Conflict();}
        return Results.Ok(new {row.PositionSeconds,row.ExpiresUtc});
    }

    private static async Task<IResult?> RenewalGuardAsync(LibraryDbContext db,PlaybackSession row,IConfiguration configuration,HttpContext http,CancellationToken ct)
    {
        if(!await LearningPlaybackAccess.AllowedAsync(http,row.TenantId,row.CenterId,row.ContentId,row.UserId,row.LearningCourseId,row.LearningLessonId,DateTimeOffset.UtcNow,ct) || !await PlaybackAccess.EntitledAsync(db,row.TenantId,row.ContentId,row.UserId,DateTimeOffset.UtcNow,ct))return Results.NotFound();
        if(PlaybackAdmission.Enforced(configuration))
        {
            var limit=await PlaybackAdmission.TenantLimitAsync(http.RequestServices,row.TenantId,DateTimeOffset.UtcNow,ct);
            if(limit is null)return Results.StatusCode(403);
            // On downgrade, stop renewal while over capacity; do not extend any excess lease.
            if(await PlaybackAdmission.TenantCountAsync(db,row.TenantId,DateTimeOffset.UtcNow,ct)>limit.Value)
                return Results.Conflict("Tenant playback capacity exceeded.");
        }
        var media=http.RequestServices.GetService<MediaAssetDbContext>();
        if(media is null)return Results.StatusCode(503);
        if(row.DrmPackageId is not null)
        {
            if(!configuration.GetValue<bool>("MediaProtection:Drm:SessionLicenseEnabled") ||
                await DrmPlaybackEndpoints.AuthorizedPackageAsync(db,media,row,configuration,ct) is null)return Results.StatusCode(410);
        }
        else
        {
            if(await DrmProtection.IsRequiredAsync(db,row.TenantId,ct))return Results.StatusCode(410);
            if(row.HlsVariantId is null || row.AssetId is null)return Results.StatusCode(410);
            var asset=await media.Assets.AsNoTracking().SingleOrDefaultAsync(x=>x.TenantId==row.TenantId && x.Id==row.AssetId &&
                x.ContentId==row.ContentId && x.Status=="Ready",ct);
            var variant=await media.Variants.AsNoTracking().SingleOrDefaultAsync(x=>x.TenantId==row.TenantId && x.AssetId==row.AssetId &&
                x.Id==row.HlsVariantId && x.Format=="HLS",ct);
            if(asset is null || variant is null ||
                await media.VariantDisposals.AnyAsync(x=>x.TenantId==row.TenantId && x.VariantId==variant.Id && x.Status=="Held",ct) ||
                !await StorageRegionPolicy.AllowsAsync(media,row.TenantId,variant.StorageLocationCode,ct))return Results.StatusCode(410);
            if(string.Equals(row.MediaKind, "Video", StringComparison.Ordinal) && await media.WatermarkPolicies.AnyAsync(x=>x.TenantId==row.TenantId && x.Enabled &&
                (variant.WatermarkRevision==null || x.Revision!=variant.WatermarkRevision),ct))return Results.StatusCode(410);
            if((HlsSessionEncryption.Enabled(configuration) && row.HlsKeyVersion is null) ||
                (row.WatermarkCode!=null && configuration.GetValue<bool>("MediaProtection:EmbeddedSessionWatermarkEnabled") && !row.EmbeddedWatermarkRequired) ||
                ((row.HlsKeyVersion!=null || row.EmbeddedWatermarkRequired) && !configuration.GetValue<bool>("Storage:HlsSegmentProxyEnabled")))
                return Results.Conflict("Restart playback for current protection policy.");
        }
        if(!await PlaybackWatermark.IsCurrentAsync(db,row,ct))return Results.Conflict("Restart playback for current protection policy.");
        if(row.HlsKeyVersion is not null && !await HlsKeyLifecycle.CanDeliverAsync(db,row.HlsKeyVersion,configuration,ct))return Results.StatusCode(410);
        return null;
    }

    private static async Task<IResult> End(Guid tenant, Guid session, LibraryDbContext db, ClaimsPrincipal user, CancellationToken ct)
    {
        var uid = Uid(user);
        if (uid <= 0) return Results.Unauthorized();
        var count = await db.PlaybackSessions.Where(x => x.TenantId == tenant && x.Id == session && x.UserId == uid && x.EndedUtc == null)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.EndedUtc, (DateTimeOffset?)DateTimeOffset.UtcNow), ct);
        return count == 0 ? Results.NotFound() : Results.NoContent();
    }

    private static async Task<List<MediaAsset>> FindAssetsAsync(MediaAssetDbContext media,Guid tenant,Guid content,string mediaKind,Guid? assetId,CancellationToken ct)
    {
        var mime = string.Equals(mediaKind, "Audio", StringComparison.Ordinal) ? "audio/" : "video/";
        var candidates = media.Assets.AsNoTracking().Where(a => a.TenantId == tenant && a.ContentId == content &&
            a.Status == "Ready" && a.ContentType.StartsWith(mime) && a.DurationMilliseconds > 0 &&
            a.DurationMilliseconds <= 86400000 &&
            media.Variants.Any(v => v.TenantId == tenant && v.AssetId == a.Id && v.Format == "HLS" && v.IsActive));
        if (assetId.HasValue) candidates = candidates.Where(a => a.Id == assetId.Value);
        var assets = await candidates.OrderBy(a => a.CreatedUtc).ThenBy(a => a.Id).Take(2).ToListAsync(ct);
        return assets;
    }

    private static async Task<IResult?> ApplyProtectionAsync(LibraryDbContext db,HttpContext http,IConfiguration configuration,PlaybackSession row,Guid variantId,string? country,CancellationToken ct)
    {
        var policy=await db.PlaybackWatermarkPolicies.AsNoTracking().SingleOrDefaultAsync(x=>x.TenantId==row.TenantId,ct);
        PlaybackWatermark.Assign(row,policy);
        row.HlsVariantId=variantId;
        row.RegionalCountry=country;
        row.EmbeddedWatermarkRequired=row.WatermarkCode!=null && configuration.GetValue<bool>("MediaProtection:EmbeddedSessionWatermarkEnabled");
        if((row.EmbeddedWatermarkRequired || HlsSessionEncryption.Enabled(configuration)) &&
            !configuration.GetValue<bool>("Storage:HlsSegmentProxyEnabled")) return Results.StatusCode(503);
        if(HlsSessionEncryption.Enabled(configuration))
        {
            try { row.HlsKeyVersion=await HlsKeyLifecycle.ActiveAsync(db,http.RequestServices.GetRequiredService<HlsSessionEncryption>(),configuration,ct); }
            catch(Exception) { return Results.StatusCode(503); }
        }
        return null;
    }

    private static async Task<IResult> AdmitPlaybackAsync(Guid tenant,Guid center,Guid content,long uid,Guid? learningCourseId,Guid? learningLessonId,LibraryDbContext db,MediaAssetDbContext media,HttpContext http,IConfiguration configuration,string? country,MediaAsset selected,MediaVariant variant,string mediaKind,CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, ct);
        if(PlaybackAdmission.Enforced(configuration) && !await PlaybackAdmission.LockAsync(db,tenant,uid,ct,tenantWide:true))
            return Results.Conflict("Playback admission busy; retry.");
        if(!await PlaybackAdmission.LockAsync(db,tenant,uid,ct))return Results.Conflict("Playback admission busy; retry.");
        var now=DateTimeOffset.UtcNow;
        var tenantGuard=await PlaybackAdmission.CheckTenantAsync(db,http,configuration,tenant,now,ct);
        if(tenantGuard is not null)return tenantGuard;
        if(!await LearningPlaybackAccess.AllowedAsync(http,tenant,center,content,uid,learningCourseId,learningLessonId,now,ct) || !await PlaybackAccess.EntitledAsync(db,tenant,content,uid,now,ct))return Results.NotFound();
        var restricted=await db.RegionalRights.AnyAsync(x=>x.TenantId==tenant && x.ContentId==content,ct);
        if(!await PlaybackAccess.IsPublishedAsync(db,tenant,center,content,DateTimeOffset.UtcNow,ct,country))return Results.NotFound();
        if(await DrmProtection.IsRequiredAsync(db,tenant,ct)) return Results.Conflict("DRM delivery is not available yet.");
        if (await PlaybackAdmission.CountAsync(db,tenant,uid,now,ct) >= PlaybackAdmission.UserLimit)
            return Results.Conflict("Concurrent session limit reached.");
        var row = new PlaybackSession { TenantId = tenant, CenterId = center, ContentId = content, UserId = uid,
            LearningCourseId=learningCourseId, LearningLessonId=learningLessonId, AssetId = selected.Id, MediaKind = mediaKind, DurationSeconds = (int)Math.Ceiling(selected.DurationMilliseconds!.Value / 1000d),
            StartedUtc = now, LastSeenUtc = now, ExpiresUtc = now.AddMinutes(2) };
        var protectionError=await ApplyProtectionAsync(db,http,configuration,row,variant.Id,restricted?country:null,ct);
        if(protectionError is not null)return protectionError;
        var deliveryEdge=await RegionalCdnEndpoints.SelectAsync(media,tenant,http,configuration,ct);
        db.PlaybackSessions.Add(row); await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
        http.Response.Headers.CacheControl="private, no-store";
        return Results.Ok(new { row.Id, row.AssetId, row.ExpiresUtc, row.DurationSeconds, row.HlsVariantId, deliveryEdge, encrypted=row.HlsKeyVersion!=null, embeddedWatermark=row.EmbeddedWatermarkRequired, watermark=PlaybackWatermark.Describe(row) });
    }
}
