using System.Security.Claims;
using System.Security.Cryptography;
using Kian.InternetRadio.Api.Platform.Infrastructure;
using Kian.InternetRadio.Api.Tenancy;
using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Api.Platform;

public static class DrmPlaybackEndpoints
{
    public static void Map(WebApplication app)
    {
        var g=app.MapGroup("/api/v1/tenants/{tenant:guid}/drm/playback").RequireAuthorization().RequireRateLimiting("tenant-api");
        g.MapPost("/centers/{center:guid}/contents/{content:guid}/sessions",Start);
        g.MapPost("/sessions/{session:guid}/license",License);
        g.MapPost("/sessions/{session:guid}/manifest",Manifest);
    }
    private static long Uid(ClaimsPrincipal user)=>long.TryParse(user.FindFirst(ClaimTypes.NameIdentifier)?.Value, System.Globalization.CultureInfo.InvariantCulture,out var id)?id:0;
    private static bool Supported(string system,DrmProtectionPolicy policy,DrmPackage package)=>system switch
    {
        "Widevine"=>policy.Widevine && package.Widevine,
        "PlayReady"=>policy.PlayReady && package.PlayReady,
        "FairPlay"=>policy.FairPlay && package.FairPlay,
        _=>false
    };
    public sealed record StartRequest(Guid PackageId,string System,Guid? LearningCourseId=null,Guid? LearningLessonId=null);
    private static async Task<IResult> Start(Guid tenant,Guid center,Guid content,StartRequest input,LibraryDbContext db,
        MediaAssetDbContext media,TenantAccess access,ClaimsPrincipal user,IConfiguration config,HttpContext http,CancellationToken ct)
    {
        if(!config.GetValue<bool>("MediaProtection:Drm:SessionLicenseEnabled")) return Results.StatusCode(503);
        var uid=Uid(user);
        if(uid<=0 || !await access.Centers(user,tenant).AnyAsync(x=>x.PublicId==center,ct)) return Results.NotFound();
        try
        {
            await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
            if(PlaybackAdmission.Enforced(config) && !await PlaybackAdmission.LockAsync(db,tenant,uid,ct,tenantWide:true))
                return Results.Conflict("Playback admission busy; retry.");
            if(!await PlaybackAdmission.LockAsync(db,tenant,uid,ct))return Results.Conflict("Playback admission busy; retry.");
            var now=DateTimeOffset.UtcNow;
            var tenantGuard=await PlaybackAdmission.CheckTenantAsync(db,http,config,tenant,now,ct);
            if(tenantGuard is not null)return tenantGuard;
            if(!await LearningPlaybackAccess.AllowedAsync(http,tenant,center,content,uid,input.LearningCourseId,input.LearningLessonId,now,ct) || !await PlaybackAccess.EntitledAsync(db,tenant,content,uid,now,ct))return Results.NotFound();
            var policy=await db.DrmProtectionPolicies.AsNoTracking().SingleOrDefaultAsync(x=>x.TenantId==tenant && x.Required,ct);
            var package=await db.DrmPackages.AsNoTracking().SingleOrDefaultAsync(x=>x.TenantId==tenant && x.Id==input.PackageId &&
                x.ContentId==content && x.Status=="Verified",ct);
            if(policy is null || package is null || !DrmStructuralEvidence.Allows(package,config) || !Supported(input.System,policy,package) ||
                !await PlaybackAccess.IsPublishedAsync(db,tenant,center,content,now,ct)) return Results.NotFound();
            if(!config.GetValue<bool>($"MediaProtection:Drm:Providers:{package.ProviderCode}:Enabled")) return Results.StatusCode(503);
            var item=await db.Contents.AsNoTracking().SingleAsync(x=>x.TenantId==tenant && x.Id==content,ct);
            if(item.MediaKind is not ("Audio" or "Video")) return Results.Conflict();
            var mime=string.Equals(item.MediaKind, "Video", StringComparison.Ordinal)?"video/":"audio/";
            var asset=await media.Assets.AsNoTracking().SingleOrDefaultAsync(x=>x.TenantId==tenant && x.Id==package.AssetId &&
                x.ContentId==content && x.Status=="Ready" && x.ContentType.StartsWith(mime) && x.DurationMilliseconds>0 &&
                x.DurationMilliseconds<=86400000 && x.Sha256==package.SourceSha256,ct);
            if(asset is null || package.SourceSha256 is null || package.PackageSha256 is null) return Results.Conflict();
            if(await media.StorageRegions.AnyAsync(x=>x.TenantId==tenant,ct))return Results.Conflict("DRM package residency is not verified.");
            // No downgrade of existing watermark requirements: DRM packaging has not yet implemented them.
            if(string.Equals(item.MediaKind, "Video", StringComparison.Ordinal) && (await db.PlaybackWatermarkPolicies.AnyAsync(x=>x.TenantId==tenant && x.Enabled,ct) ||
                await media.WatermarkPolicies.AnyAsync(x=>x.TenantId==tenant && x.Enabled,ct))) return Results.Conflict("DRM watermark integration unavailable.");
            if(await PlaybackAdmission.CountAsync(db,tenant,uid,now,ct)>=PlaybackAdmission.UserLimit)
                return Results.Conflict("Concurrent session limit reached.");
            var row=new PlaybackSession{TenantId=tenant,CenterId=center,ContentId=content,UserId=uid,AssetId=asset.Id,
                LearningCourseId=input.LearningCourseId,LearningLessonId=input.LearningLessonId,MediaKind=item.MediaKind,DurationSeconds=(int)Math.Ceiling(asset.DurationMilliseconds!.Value/1000d),
                DrmPackageId=package.Id,DrmPolicyRevision=policy.Revision,DrmSystem=input.System,StartedUtc=now,LastSeenUtc=now,ExpiresUtc=now.AddMinutes(2)};
            return await PersistSessionAsync(db,tx,row,http,config,ct);
        }
        catch(Exception ex) when(!ct.IsCancellationRequested && PlaybackAdmission.IsContention(ex))
        { return Results.Conflict("Playback admission busy; retry."); }
    }
    internal static async Task<DrmPackage?> AuthorizedPackageAsync(LibraryDbContext db,MediaAssetDbContext media,PlaybackSession row,IConfiguration config,CancellationToken ct)
    {
        var now=DateTimeOffset.UtcNow;
        if(row.DrmPackageId is null || row.DrmSystem is null || row.DrmPolicyRevision is null || row.EndedUtc!=null || row.ExpiresUtc<=now) return null;
        if(!await PlaybackAccess.EntitledAsync(db,row.TenantId,row.ContentId,row.UserId,now,ct))return null;
        var policy=await db.DrmProtectionPolicies.AsNoTracking().SingleOrDefaultAsync(x=>x.TenantId==row.TenantId &&
            x.Required && x.Revision==row.DrmPolicyRevision,ct);
        var package=await db.DrmPackages.AsNoTracking().SingleOrDefaultAsync(x=>x.TenantId==row.TenantId && x.Id==row.DrmPackageId &&
            x.AssetId==row.AssetId && x.ContentId==row.ContentId && x.Status=="Verified",ct);
        if(policy is null || package is null || !config.GetValue<bool>($"MediaProtection:Drm:Providers:{package.ProviderCode}:Enabled") || !DrmStructuralEvidence.Allows(package,config) || !Supported(row.DrmSystem,policy,package) || package.SourceSha256 is null || package.PackageSha256 is null ||
            !await PlaybackAccess.IsPublishedAsync(db,row.TenantId,row.CenterId,row.ContentId,now,ct) ||
            !await media.Assets.AnyAsync(x=>x.TenantId==row.TenantId && x.Id==row.AssetId && x.ContentId==row.ContentId &&
                x.Status=="Ready" && x.Sha256==package.SourceSha256,ct)) return null;
        if(await media.StorageRegions.AnyAsync(x=>x.TenantId==row.TenantId,ct))return null;
        if(string.Equals(row.MediaKind, "Video", StringComparison.Ordinal) && (await db.PlaybackWatermarkPolicies.AnyAsync(x=>x.TenantId==row.TenantId && x.Enabled,ct) ||
            await media.WatermarkPolicies.AnyAsync(x=>x.TenantId==row.TenantId && x.Enabled,ct))) return null;
        return package;
    }
    private static async Task<IResult> Manifest(Guid tenant,Guid session,LibraryDbContext db,MediaAssetDbContext media,
        TenantAccess access,ClaimsPrincipal user,IConfiguration config,IDrmLicenseProvider provider,HttpContext http,CancellationToken ct)
    {
        http.Response.Headers.CacheControl="private, no-store";
        if(!config.GetValue<bool>("MediaProtection:Drm:SessionLicenseEnabled") ||
            !config.GetValue<bool>("MediaProtection:Drm:ManifestDeliveryEnabled")) return Results.StatusCode(503);
        var uid=Uid(user); var now=DateTimeOffset.UtcNow;
        if(uid<=0) return Results.NotFound();
        var row=await db.PlaybackSessions.AsNoTracking().SingleOrDefaultAsync(x=>x.TenantId==tenant && x.Id==session &&
            x.UserId==uid && x.DrmPackageId!=null && x.EndedUtc==null && x.ExpiresUtc>now,ct);
        if(row is null || !await access.Centers(user,tenant).AnyAsync(x=>x.PublicId==row.CenterId,ct)) return Results.NotFound();
        if(!await PlaybackAdmission.DeliveryAllowedAsync(db,http,config,tenant,DateTimeOffset.UtcNow,ct))return Results.StatusCode(403);
        var package=await AuthorizedPackageAsync(db,media,row,config,ct);
        if(package is null || !await LearningPlaybackAccess.AllowedAsync(http,tenant,row.CenterId,row.ContentId,uid,row.LearningCourseId,row.LearningLessonId,DateTimeOffset.UtcNow,ct)) return Results.StatusCode(410);
        var lifetime=Math.Min(60,(int)Math.Floor((row.ExpiresUtc-DateTimeOffset.UtcNow).TotalSeconds)-5);
        if(lifetime<1) return Results.StatusCode(410);
        DrmManifestGrant grant;
        try
        {
            grant=await provider.ManifestAsync(package,new DrmLicenseContext(tenant,package.AssetId,row.Id,row.DrmSystem!,lifetime),ct);
        }
        catch(Exception) when(!ct.IsCancellationRequested) { return Results.StatusCode(502); }
        var current=await db.PlaybackSessions.AsNoTracking().SingleOrDefaultAsync(x=>x.TenantId==tenant && x.Id==session &&
            x.UserId==uid && x.EndedUtc==null && x.ExpiresUtc>DateTimeOffset.UtcNow,ct);
        if(current is null || grant.ExpiresUtc<=DateTimeOffset.UtcNow || grant.ExpiresUtc>current.ExpiresUtc ||
            !await access.Centers(user,tenant).AnyAsync(x=>x.PublicId==current.CenterId,ct) ||
            !await PlaybackAdmission.DeliveryAllowedAsync(db,http,config,tenant,DateTimeOffset.UtcNow,ct) || await AuthorizedPackageAsync(db,media,current,config,ct) is null || !await LearningPlaybackAccess.AllowedAsync(http,tenant,current.CenterId,current.ContentId,uid,current.LearningCourseId,current.LearningLessonId,DateTimeOffset.UtcNow,ct)) return Results.StatusCode(410);
        return Results.Ok(new {manifestUrl=grant.Url,grant.Format,grant.ExpiresUtc});
    }
    private static async Task<IResult> License(Guid tenant,Guid session,LibraryDbContext db,MediaAssetDbContext media,
        TenantAccess access,ClaimsPrincipal user,IConfiguration config,IDrmLicenseProvider provider,HttpContext http,CancellationToken ct)
    {
        http.Response.Headers.CacheControl="private, no-store";
        if(!config.GetValue<bool>("MediaProtection:Drm:SessionLicenseEnabled")) return Results.StatusCode(503);
        var uid=Uid(user); var now=DateTimeOffset.UtcNow;
        var row=await db.PlaybackSessions.AsNoTracking().SingleOrDefaultAsync(x=>x.TenantId==tenant && x.Id==session &&
            x.UserId==uid && x.DrmPackageId!=null && x.EndedUtc==null && x.ExpiresUtc>now,ct);
        if(uid<=0 || row is null || !await access.Centers(user,tenant).AnyAsync(x=>x.PublicId==row.CenterId,ct)) return Results.NotFound();
        if(!await PlaybackAdmission.DeliveryAllowedAsync(db,http,config,tenant,DateTimeOffset.UtcNow,ct))return Results.StatusCode(403);
        var package=await AuthorizedPackageAsync(db,media,row,config,ct);
        if(package is null) return Results.StatusCode(410);
        if(!string.Equals(http.Request.ContentType, "application/octet-stream", StringComparison.Ordinal) || http.Request.ContentLength is >65536 or 0) return Results.BadRequest();
        using var buffer=new MemoryStream();
        var chunk=new byte[8192];
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(10));
        byte[]? challenge=null; byte[]? license=null;
        try
        {
            var readError=await ReadChallengeAsync(http,buffer,chunk,timeout.Token);
            if(readError is not null)return readError;
            challenge=buffer.ToArray();
            var lifetime=Math.Min(120,(int)Math.Floor((row.ExpiresUtc-DateTimeOffset.UtcNow).TotalSeconds)-5);
            if(lifetime<1) return Results.StatusCode(410);
            license=await provider.IssueAsync(package,new DrmLicenseContext(tenant,package.AssetId,row.Id,row.DrmSystem!,lifetime),challenge,timeout.Token);
            var current=await db.PlaybackSessions.AsNoTracking().SingleOrDefaultAsync(x=>x.Id==session && x.TenantId==tenant &&
                x.UserId==uid && x.EndedUtc==null && x.ExpiresUtc>DateTimeOffset.UtcNow,ct);
            if(current is null || !await access.Centers(user,tenant).AnyAsync(x=>x.PublicId==row.CenterId,ct) ||
                !await PlaybackAdmission.DeliveryAllowedAsync(db,http,config,tenant,DateTimeOffset.UtcNow,ct) || await AuthorizedPackageAsync(db,media,current,config,ct) is null || !await LearningPlaybackAccess.AllowedAsync(http,tenant,current.CenterId,current.ContentId,uid,current.LearningCourseId,current.LearningLessonId,DateTimeOffset.UtcNow,ct)) return Results.StatusCode(410);
            // IResult owns and clears the response bytes even on disconnect.
            var result=new HlsKeyResponse(license); license=null; return result;
        }
        catch(Exception) when(!ct.IsCancellationRequested) { return Results.StatusCode(502); }
        finally
        {
            ClearLicenseBuffers(buffer,chunk,challenge,license);
        }
    }

    private static async Task<IResult> PersistSessionAsync(LibraryDbContext db,Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction tx,PlaybackSession row,HttpContext http,IConfiguration config,CancellationToken ct)
    {
        db.PlaybackSessions.Add(row); await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
        http.Response.Headers.CacheControl="private, no-store";
        return Results.Ok(new {row.Id,row.AssetId,row.DrmPackageId,row.DrmSystem,row.ExpiresUtc,row.DurationSeconds,
            licenseUrl=$"/api/v1/tenants/{row.TenantId:D}/drm/playback/sessions/{row.Id:D}/license",manifestAvailable=config.GetValue<bool>("MediaProtection:Drm:ManifestDeliveryEnabled"),
            manifestGrantUrl=$"/api/v1/tenants/{row.TenantId:D}/drm/playback/sessions/{row.Id:D}/manifest"});
    }

    private static async Task<IResult?> ReadChallengeAsync(HttpContext http,MemoryStream buffer,byte[] chunk,CancellationToken ct)
    {
        int n;
        while((n=await http.Request.Body.ReadAsync(chunk.AsMemory(),ct))!=0)
        {
            if(buffer.Length+n>65536) return Results.StatusCode(413);
            await buffer.WriteAsync(chunk.AsMemory(0,n),ct);
        }
        if(buffer.Length==0) return Results.BadRequest();
        return null;
    }

    private static void ClearLicenseBuffers(MemoryStream buffer,byte[] chunk,byte[]? challenge,byte[]? license)
    {
        CryptographicOperations.ZeroMemory(chunk);
        if(buffer.TryGetBuffer(out var stored)) CryptographicOperations.ZeroMemory(stored.AsSpan());
        if(challenge is not null) CryptographicOperations.ZeroMemory(challenge);
        if(license is not null) CryptographicOperations.ZeroMemory(license);
    }
}
