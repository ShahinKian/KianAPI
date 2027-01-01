#nullable enable
using System.Security.Claims;
using Kian.InternetRadio.Api.Tenancy;
using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Api.Platform;

public static class PlaybackHistoryEndpoints
{
    public static void Map(RouteGroupBuilder group)
    {
        group.MapGet("/centers/{center:guid}/me/history",History);
        group.MapGet("/centers/{center:guid}/me/continue",Continue);
        group.MapGet("/centers/{center:guid}/me/resume/{content:guid}",Resume);
        group.MapGet("/centers/{center:guid}/me/learning-resume/{course:guid}/{lesson:guid}/{content:guid}",LearningResume);
    }
    private static long Actor(ClaimsPrincipal user)=>
        long.TryParse(user.FindFirst(ClaimTypes.NameIdentifier)?.Value, System.Globalization.CultureInfo.InvariantCulture,out var id)?id:0;
    private static Task<bool> Allowed(TenantAccess access,ClaimsPrincipal user,Guid tenant,Guid center,CancellationToken ct)=>
        access.Centers(user,tenant).AnyAsync(x=>x.PublicId==center,ct);
    private static IQueryable<PlaybackSession> Visible(LibraryDbContext db,Guid tenant,Guid center,long actor,string? country)
    {
        var available=OnDemandCatalogEndpoints.Available(db,tenant,center,DateTimeOffset.UtcNow,country);
        return db.PlaybackSessions.AsNoTracking().Where(s=>s.TenantId==tenant && s.CenterId==center &&
            s.UserId==actor && s.LearningCourseId==null && s.LearningLessonId==null && s.AssetId!=null && (s.PositionUpdatedUtc!=null || s.PositionSeconds>0) && s.DurationSeconds>0 &&
            available.Any(c=>c.Id==s.ContentId));
    }
    private static IQueryable<PlaybackSession> Latest(IQueryable<PlaybackSession> rows)=>
        rows.Where(s=>!rows.Any(t=>t.ContentId==s.ContentId && t.AssetId==s.AssetId &&
            ((t.PositionUpdatedUtc??t.LastSeenUtc)>(s.PositionUpdatedUtc??s.LastSeenUtc) || ((t.PositionUpdatedUtc??t.LastSeenUtc)==(s.PositionUpdatedUtc??s.LastSeenUtc) && t.Id.CompareTo(s.Id)>0))));
    private static Task<IResult> History(Guid tenant,Guid center,LibraryDbContext db,TenantAccess access,
        ClaimsPrincipal user,HttpContext http,CancellationToken ct,int page=1,int size=24)=>
        List(tenant,center,db,access,user,http,ct,page,size,false);
    private static Task<IResult> Continue(Guid tenant,Guid center,LibraryDbContext db,TenantAccess access,
        ClaimsPrincipal user,HttpContext http,CancellationToken ct,int page=1,int size=24)=>
        List(tenant,center,db,access,user,http,ct,page,size,true);
    private static async Task<IResult> List(Guid tenant,Guid center,LibraryDbContext db,TenantAccess access,
        ClaimsPrincipal user,HttpContext http,CancellationToken ct,int page,int size,bool unfinished)
    {
        var actor=Actor(user);
        if(actor<=0 || !await Allowed(access,user,tenant,center,ct)) return Results.NotFound();
        if(page is <1 or >1000 || size is <1 or >100) return Results.BadRequest();
        var rows=Visible(db,tenant,center,actor,PlaybackAccess.Region(http,http.RequestServices.GetRequiredService<IConfiguration>()));
        if(unfinished) rows=Latest(rows).Where(x=>x.PositionSeconds>0 && x.PositionSeconds<x.DurationSeconds);
        var items=await (from s in rows
            join c in LocalizedContent.Project(db,OnDemandCatalogEndpoints.Available(db,tenant,center,DateTimeOffset.UtcNow,PlaybackAccess.Region(http,http.RequestServices.GetRequiredService<IConfiguration>())),http) on s.ContentId equals c.Id
            orderby (s.PositionUpdatedUtc??s.LastSeenUtc) descending,s.Id descending
            select new {s.ContentId,s.AssetId,c.Title,c.MediaKind,c.TranslationCulture,s.PositionSeconds,s.DurationSeconds,
                s.LastSeenUtc,s.PositionUpdatedUtc,s.CreditedPlaybackSeconds,completed=s.PositionSeconds>=s.DurationSeconds})
            .Skip((page-1)*size).Take(size+1).ToListAsync(ct);
        http.Response.Headers.CacheControl="private, no-store";
        return Results.Ok(new {page,size,hasMore=items.Count>size,items=items.Take(size)});
    }
    private static async Task<IResult> LearningResume(Guid tenant,Guid center,Guid course,Guid lesson,Guid content,Guid assetId,LibraryDbContext db,TenantAccess access,ClaimsPrincipal user,HttpContext http,CancellationToken ct)
    {
        var actor=Actor(user);var now=DateTimeOffset.UtcNow;
        if(actor<=0 || assetId==Guid.Empty || !await Allowed(access,user,tenant,center,ct) || !await LearningPlaybackAccess.AllowedAsync(http,tenant,center,content,actor,course,lesson,now,ct) || !await PlaybackAccess.EntitledAsync(db,tenant,content,actor,now,ct) || !await PlaybackAccess.IsPublishedAsync(db,tenant,center,content,now,ct,PlaybackAccess.Region(http,http.RequestServices.GetRequiredService<IConfiguration>())))return Results.NotFound();
        var row=await db.PlaybackSessions.AsNoTracking().Where(x=>x.TenantId==tenant && x.CenterId==center && x.UserId==actor && x.LearningCourseId==course && x.LearningLessonId==lesson && x.ContentId==content && x.AssetId==assetId && x.PositionUpdatedUtc!=null).OrderByDescending(x=>x.PositionUpdatedUtc).ThenByDescending(x=>x.Id).Select(x=>new{x.PositionSeconds,x.DurationSeconds}).FirstOrDefaultAsync(ct);
        http.Response.Headers.CacheControl="private, no-store";
        return Results.Ok(new{resumeSeconds=row is null || row.PositionSeconds>=row.DurationSeconds?0:row.PositionSeconds});
    }
    private static async Task<IResult> Resume(Guid tenant,Guid center,Guid content,Guid assetId,LibraryDbContext db,
        TenantAccess access,ClaimsPrincipal user,HttpContext http,CancellationToken ct)
    {
        var actor=Actor(user);
        if(actor<=0 || !await Allowed(access,user,tenant,center,ct)) return Results.NotFound();
        if(assetId==Guid.Empty) return Results.BadRequest();
        var row=await Visible(db,tenant,center,actor,PlaybackAccess.Region(http,http.RequestServices.GetRequiredService<IConfiguration>())).Where(x=>x.ContentId==content && x.AssetId==assetId)
            .OrderByDescending(x=>x.PositionUpdatedUtc??x.LastSeenUtc).ThenByDescending(x=>x.Id)
            .Select(x=>new {x.ContentId,x.AssetId,x.PositionSeconds,x.DurationSeconds,x.LastSeenUtc,x.PositionUpdatedUtc,x.CreditedPlaybackSeconds})
            .FirstOrDefaultAsync(ct);
        if(row is null) return Results.NotFound();
        http.Response.Headers.CacheControl="private, no-store";
        return Results.Ok(new {row.ContentId,row.AssetId,row.PositionSeconds,row.DurationSeconds,row.LastSeenUtc,row.PositionUpdatedUtc,row.CreditedPlaybackSeconds,
            completed=row.PositionSeconds>=row.DurationSeconds,resumeSeconds=row.PositionSeconds>=row.DurationSeconds?0:row.PositionSeconds});
    }
}
