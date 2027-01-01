#nullable enable
using System.Security.Claims;
using Kian.InternetRadio.Api.Tenancy;
using Kian.InternetRadio.Api.Platform.Infrastructure;
using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;
namespace Kian.InternetRadio.Api.Platform;
// Narrow opt-in original-file delivery pilot; not DRM or a streaming proxy.
internal static class ClassroomArchiveEndpoints
{
    internal static void Map(RouteGroupBuilder room)
    {
        room.MapGet("/archive",List);
        room.MapGet("/archive/{recording:guid}/media",Media);
    }
    internal static async Task<DateTimeOffset?> Eligible(Guid tenant,Guid course,Guid session,LearningDbContext db,TenantAccess access,ClaimsPrincipal user,DateTimeOffset now,CancellationToken ct)
    {
        var actor=AudienceEntitlement.Actor(user);
        if(actor<=0 || await LearningEndpoints.Allowed(db,access,user,tenant,course,false,ct) is not {Status:"Published"})return null;
        if(!await db.ClassroomSessions.AnyAsync(x=>x.TenantId==tenant && x.CourseId==course && x.Id==session && x.Status!="Cancelled" && x.EndsUtc<=now,ct) ||
            !await db.ClassroomSeats.AnyAsync(x=>x.TenantId==tenant && x.CourseId==course && x.SessionId==session && x.UserId==actor,ct) ||
            await db.ClassroomParticipations.AnyAsync(x=>x.TenantId==tenant && x.CourseId==course && x.SessionId==session && x.UserId==actor && x.RevokedUtc!=null,ct))return null;
        return await db.Enrollments.Where(x=>x.TenantId==tenant && x.CourseId==course && x.UserId==actor && x.RevokedUtc==null && x.StartsUtc<=now && x.EndsUtc>now)
            .Select(x=>(DateTimeOffset?)x.EndsUtc).SingleOrDefaultAsync(ct);
    }
    private static IQueryable<ClassroomRecording> Reviewed(LearningDbContext db,Guid tenant,Guid course,Guid session,DateTimeOffset now)=>
        db.ClassroomRecordings.AsNoTracking().Where(x=>x.TenantId==tenant && x.CourseId==course && x.SessionId==session && x.Status=="Reviewed" && x.AssetId!=null && x.WithdrawnUtc==null && x.RetainUntilUtc>now);
    private static Task<bool> Licensed(LibraryDbContext library,Guid tenant,Guid content,DateTimeOffset now,CancellationToken ct)=>
        library.Contents.AnyAsync(x=>x.TenantId==tenant && x.Id==content && x.ClassroomPrivate && x.Status=="Draft" &&
            !library.RegionalRights.Any(r=>r.TenantId==tenant && r.ContentId==content) &&
            library.Rights.Any(r=>r.TenantId==tenant && r.ContentId==content && r.AllowOnDemand && r.ValidFromUtc<=now && (r.ValidUntilUtc==null || r.ValidUntilUtc>now)),ct);
    private static async Task<IResult> List(Guid tenant,Guid course,Guid session,LearningDbContext db,LibraryDbContext library,TenantAccess access,ClaimsPrincipal user,HttpContext http,IConfiguration config,CancellationToken ct)
    {
        http.Response.Headers.CacheControl="private, no-store";
        if(!config.GetValue<bool>("Learning:Interactive:ArchiveEnabled"))return Results.NotFound();
        var now=DateTimeOffset.UtcNow;
        if(await Eligible(tenant,course,session,db,access,user,now,ct) is null)return Results.NotFound();
        var rows=await Reviewed(db,tenant,course,session,now).OrderBy(x=>x.RequestedUtc).Take(5).ToListAsync(ct);
        var items=new List<object>();
        foreach(var row in rows)
            if(await Licensed(library,tenant,row.ContentId,now,ct))items.Add(new{row.Id,row.RetainUntilUtc,mediaPath=$"archive/{row.Id:D}/media"});
        return Results.Ok(new{items});
    }
    internal static int ArchiveLifetime(DateTimeOffset deadline,DateTimeOffset now)=>
        (int)Math.Clamp(Math.Floor((deadline-now).TotalSeconds)-1,0,15);
    private static async Task<IResult> Media(Guid tenant,Guid course,Guid session,Guid recording,LearningDbContext db,LibraryDbContext library,TenantAccess access,ClaimsPrincipal user,HttpContext http,IConfiguration config,CancellationToken ct)
    {
        http.Response.Headers.CacheControl="private, no-store";
        if(!config.GetValue<bool>("Learning:Interactive:ArchiveEnabled") || !config.GetValue<bool>("Learning:Interactive:ArchiveOriginalEnabled"))return Results.NotFound();
        var now=DateTimeOffset.UtcNow;
        if(await Eligible(tenant,course,session,db,access,user,now,ct) is null)return Results.NotFound();
        var row=await Reviewed(db,tenant,course,session,now).SingleOrDefaultAsync(x=>x.Id==recording,ct);
        if(row is null || !await Licensed(library,tenant,row.ContentId,now,ct))return Results.NotFound();
        var assets=http.RequestServices.GetService<MediaAssetDbContext>();var router=http.RequestServices.GetService<MediaStorageRouter>();
        if(assets is null || router is null)return Results.StatusCode(503);
        if(await DrmProtection.IsRequiredAsync(library,tenant,ct) || HlsSessionEncryption.Enabled(config) ||
            await library.PlaybackWatermarkPolicies.AnyAsync(x=>x.TenantId==tenant && x.Enabled,ct) ||
            await assets.WatermarkPolicies.AnyAsync(x=>x.TenantId==tenant && x.Enabled,ct))return Results.NotFound();
        var asset=await assets.Assets.AsNoTracking().SingleOrDefaultAsync(x=>x.TenantId==tenant && x.ContentId==row.ContentId && x.Id==row.AssetId && x.Status=="Ready" && x.ContentType=="video/mp4",ct);
        if(asset is null || !string.Equals(asset.StorageKey, $"tenants/{tenant:D}/assets/{asset.Id:D}/original", StringComparison.Ordinal) ||
            !await StorageRegionPolicy.AllowsAsync(assets,tenant,asset.StorageLocationCode,ct))return Results.NotFound();
        if(!await PlaybackAdmission.DeliveryAllowedAsync(library,http,config,tenant,DateTimeOffset.UtcNow,ct))return Results.StatusCode(403);
        now=DateTimeOffset.UtcNow;
        var end=await Eligible(tenant,course,session,db,access,user,now,ct);
        if(end is null || !await Reviewed(db,tenant,course,session,now).AnyAsync(x=>x.Id==recording && x.AssetId==asset.Id,ct) || !await Licensed(library,tenant,row.ContentId,now,ct))return Results.NotFound();
        var rightsEnd=await library.Rights.Where(x=>x.TenantId==tenant && x.ContentId==row.ContentId && x.AllowOnDemand && x.ValidFromUtc<=now && (x.ValidUntilUtc==null || x.ValidUntilUtc>now))
            .Select(x=>x.ValidUntilUtc).ToListAsync(ct);
        if(rightsEnd.Count==0)return Results.NotFound();
        var deadline=new[]{end.Value,row.RetainUntilUtc,rightsEnd.Max(x=>x??DateTimeOffset.MaxValue)}.Min();
        var seconds=ArchiveLifetime(deadline,DateTimeOffset.UtcNow);
        if(seconds<1)return Results.NotFound();
        // Recheck mutable protection and asset state immediately before signing.
        if(await DrmProtection.IsRequiredAsync(library,tenant,ct) || HlsSessionEncryption.Enabled(config) ||
            await library.PlaybackWatermarkPolicies.AnyAsync(x=>x.TenantId==tenant && x.Enabled,ct) ||
            await assets.WatermarkPolicies.AnyAsync(x=>x.TenantId==tenant && x.Enabled,ct) ||
            !await assets.Assets.AnyAsync(x=>x.TenantId==tenant && x.Id==asset.Id && x.ContentId==row.ContentId &&
                x.Status=="Ready" && x.StorageKey==asset.StorageKey && x.StorageLocationCode==asset.StorageLocationCode,ct) ||
            !await StorageRegionPolicy.AllowsAsync(assets,tenant,asset.StorageLocationCode,ct))return Results.NotFound();
        seconds=ArchiveLifetime(deadline,DateTimeOffset.UtcNow);
        if(seconds<1)return Results.NotFound();
        var target=router.Resolve(asset.StorageLocationCode);
        return Results.Ok(new{url=new S3MediaStore(target.Client,target.Options).CreateReadUrl(tenant,asset.Id,TimeSpan.FromSeconds(seconds)),expiresInSeconds=seconds,downloadPossible=true});
    }
}
