#nullable enable
using System.Security.Claims;
using Kian.InternetRadio.Api.Tenancy;
using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Api.Platform;

internal static class LiveRecordingEndpoints
{
    internal static void Map(RouteGroupBuilder group)
    {
        group.MapGet("/channels/{channel:guid}/recordings",List);
        group.MapGet("/channels/{channel:guid}/dvr",Timeline);
        group.MapGet("/channels/{channel:guid}/dvr/coverage",Coverage);
        group.MapGet("/channels/{channel:guid}/catchup",Catchup);
        group.MapPost("/channels/{channel:guid}/recordings/{recording:guid}/export-intent",Export);
    }
    internal static async Task<LiveChannel?> Allowed(Guid tenant,Guid channel,StreamingDbContext db,TenantAccess access,ClaimsPrincipal user,CancellationToken ct)
    {
        var row=await db.LiveChannelRows.AsNoTracking().SingleOrDefaultAsync(x=>x.TenantId==tenant && x.Id==channel,ct);
        return row is not null && await access.Centers(user,tenant,true).AnyAsync(x=>x.PublicId==row.CenterId,ct)?row:null;
    }
    private static async Task<IResult> List(Guid tenant,Guid channel,StreamingDbContext db,TenantAccess access,ClaimsPrincipal user,HttpContext http,CancellationToken ct,int page=1,int size=25)
    {
        http.Response.Headers.CacheControl="private, no-store";
        if(await Allowed(tenant,channel,db,access,user,ct) is null)return Results.NotFound();
        if(page is <1 or >1000 || size is <1 or >100)return Results.BadRequest();
        return Results.Ok(await db.LiveRecordingRows.AsNoTracking().Where(x=>x.TenantId==tenant && x.ChannelId==channel)
            .OrderByDescending(x=>x.StartedUtc).ThenBy(x=>x.Id).Skip((page-1)*size).Take(size)
            .Select(x=>new{x.Id,x.StartedUtc,x.EndedUtc,x.Status,x.SizeBytes,x.RetainUntilUtc,x.ExportContentId,x.ReplayApproved,x.ReplayUntilUtc,x.ReplayRevision}).ToListAsync(ct));
    }
    private static Task<IResult> Timeline(Guid tenant,Guid channel,StreamingDbContext db,TenantAccess access,ClaimsPrincipal user,HttpContext http,CancellationToken ct)=>
        Window(tenant,channel,db,access,user,http,ct,false);
    private static Task<IResult> Catchup(Guid tenant,Guid channel,StreamingDbContext db,TenantAccess access,ClaimsPrincipal user,HttpContext http,CancellationToken ct)=>
        Window(tenant,channel,db,access,user,http,ct,true);
    private static async Task<IResult> Window(Guid tenant,Guid channel,StreamingDbContext db,TenantAccess access,ClaimsPrincipal user,HttpContext http,CancellationToken ct,bool catchup)
    {
        http.Response.Headers.CacheControl="private, no-store";
        var policy=await Allowed(tenant,channel,db,access,user,ct);
        if(policy is not {Enabled:true,RecordingEnabled:true} || (catchup?!policy.CatchupEnabled:policy.DvrSeconds<=0))return Results.NotFound();
        var now=DateTimeOffset.UtcNow;
        var start=now.AddSeconds(-Math.Clamp(policy.DvrSeconds,60,86400));
        var items=await db.LiveRecordingRows.AsNoTracking().Where(x=>x.TenantId==tenant && x.ChannelId==channel &&
            x.Status=="Archived" && x.RetainUntilUtc>now && x.EndedUtc>=start && x.EndedUtc<=now)
            .OrderByDescending(x=>x.StartedUtc).Take(100).Select(x=>new{x.Id,x.StartedUtc,x.EndedUtc,x.SizeBytes}).ToListAsync(ct);
        return Results.Ok(new{items,continuous=false,playbackAvailable=false,checkedUtc=now});
    }
    private static async Task<IResult> Coverage(Guid tenant,Guid channel,StreamingDbContext db,TenantAccess access,ClaimsPrincipal user,HttpContext http,CancellationToken ct,int seconds=300)
    {
        http.Response.Headers.CacheControl="private, no-store";
        var policy=await Allowed(tenant,channel,db,access,user,ct);
        if(policy is not {Enabled:true,RecordingEnabled:true} || policy.DvrSeconds<60)return Results.NotFound();
        if(seconds<60 || seconds>86400 || seconds>policy.DvrSeconds)return Results.BadRequest();
        var now=DateTimeOffset.UtcNow;var from=now.AddSeconds(-seconds);
        var rows=await db.LiveRecordingRows.AsNoTracking().Where(x=>x.TenantId==tenant && x.ChannelId==channel &&
            x.Status=="Archived" && x.RetainUntilUtc>now && x.EndedUtc>from && x.StartedUtc<now && x.EndedUtc<=now)
            .OrderBy(x=>x.StartedUtc).ThenBy(x=>x.Id).Take(10001).Select(x=>new{x.StartedUtc,x.EndedUtc}).ToListAsync(ct);
        if(rows.Count>10000)return Results.StatusCode(422);
        var coverage=DvrCapturePolicy.Measure(rows.Where(x=>x.EndedUtc.HasValue).Select(x=>new DvrCapturePolicy.Interval(x.StartedUtc,x.EndedUtc!.Value)),from,now);
        return Results.Ok(new{fromUtc=from,toUtc=now,coverage.ObservedSeconds,coverage.GapSeconds,coverage.ValidIntervals,
            frameAccurate=false,continuous=false,playbackAvailable=false});
    }
    public sealed record ExportRequest(Guid ContentId);
    private static async Task<IResult> Export(Guid tenant,Guid channel,Guid recording,ExportRequest input,StreamingDbContext db,LibraryDbContext library,
        TenantAccess access,ClaimsPrincipal user,HttpContext http,CancellationToken ct)
    {
        http.Response.Headers.CacheControl="private, no-store";
        var policy=await Allowed(tenant,channel,db,access,user,ct);
        if(policy is not {RecordingEnabled:true} || input.ContentId==Guid.Empty)return Results.NotFound();
        var now=DateTimeOffset.UtcNow;
        if(!await library.Contents.AsNoTracking().AnyAsync(x=>x.TenantId==tenant && x.Id==input.ContentId && x.Status=="Draft" && x.MediaKind==policy.MediaKind,ct))return Results.NotFound();
        var rows=db.LiveRecordingRows.Where(x=>x.TenantId==tenant && x.ChannelId==channel && x.Id==recording &&
            x.Status=="Archived" && x.RetainUntilUtc>now);
        var changed=await rows.Where(x=>x.ExportContentId==null).ExecuteUpdateAsync(s=>s.SetProperty(x=>x.ExportContentId,(Guid?)input.ContentId),ct);
        if(changed!=1 && !await rows.AnyAsync(x=>x.ExportContentId==input.ContentId,ct))return Results.Conflict();
        return Results.Ok(new{recording,contentId=input.ContentId,status="IntentRecorded",assetCreated=false,publicationAvailable=false});
    }
}
