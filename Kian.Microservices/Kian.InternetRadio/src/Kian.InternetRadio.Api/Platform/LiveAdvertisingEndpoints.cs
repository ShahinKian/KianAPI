#nullable enable
using System.Security.Claims;
using Kian.InternetRadio.Api.Tenancy;
using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Api.Platform;

// Client-side live insertion decision; not server-side splicing or a billable impression.
internal static class LiveAdvertisingEndpoints
{
    internal static void Map(RouteGroupBuilder group)
    {
        group.MapGet("/channels/{channel:guid}/advertising/breaks",List);
        group.MapDelete("/channels/{channel:guid}/advertising/breaks/{cue:guid}",Cancel);
        group.MapPost("/channels/{channel:guid}/audience/sessions/{session:guid}/advertising/decision",Decide);
    }

    private static async Task<IResult> List(Guid tenant,Guid channel,StreamingDbContext db,TenantAccess access,ClaimsPrincipal user,
        HttpContext http,CancellationToken ct,DateTimeOffset? from=null,DateTimeOffset? to=null)
    {
        http.Response.Headers.CacheControl="private, no-store";
        if(await LiveRecordingEndpoints.Allowed(tenant,channel,db,access,user,ct) is null)return Results.NotFound();
        var start=from??DateTimeOffset.UtcNow;var end=to??start.AddDays(1);
        if(end<=start || end-start>TimeSpan.FromDays(7))return Results.BadRequest();
        return Results.Ok(await db.LiveAdBreakRows.AsNoTracking().Where(x=>x.ChannelId==channel && x.StartUtc>=start && x.StartUtc<end)
            .OrderBy(x=>x.StartUtc).ThenBy(x=>x.Id).Take(500).Select(x=>new{x.Id,x.StartUtc,x.DurationSeconds,x.Status}).ToListAsync(ct));
    }

    private static async Task<IResult> Cancel(Guid tenant,Guid channel,Guid cue,StreamingDbContext db,TenantAccess access,ClaimsPrincipal user,HttpContext http,CancellationToken ct)
    {
        http.Response.Headers.CacheControl="private, no-store";
        if(await LiveRecordingEndpoints.Allowed(tenant,channel,db,access,user,ct) is null)return Results.NotFound();
        var now=DateTimeOffset.UtcNow;
        return await db.LiveAdBreakRows.Where(x=>x.ChannelId==channel && x.Id==cue && x.Status=="Scheduled" && x.StartUtc>now)
            .ExecuteUpdateAsync(s=>s.SetProperty(x=>x.Status,"Cancelled"),ct)==1?Results.NoContent():Results.NotFound();
    }

    internal static string? BreakKey(DateTimeOffset started,DateTimeOffset now,int interval)
    {
        if(interval is <60 or >86400 || now<started)return null;
        var elapsed=(long)(now-started).TotalSeconds;
        var bucket=elapsed/interval;
        return bucket>0 && elapsed%interval<=10?$"live-period-{bucket}":null;
    }

    public sealed record DecisionRequest(Guid? CueId);
    private static async Task<IResult> Decide(Guid tenant,Guid channel,Guid session,DecisionRequest input,StreamingDbContext db,
        TenantAccess access,ClaimsPrincipal user,HttpContext http,IConfiguration config,CancellationToken ct)
    {
        http.Response.Headers.CacheControl="private, no-store";
        if(!config.GetValue<bool>("LiveStreaming:Advertising:Enabled"))return Results.NotFound();
        var grant=await LiveAudienceEndpoints.AuthorizeAsync(tenant,channel,session,db,access,user,http,ct);
        if(grant is null)return Results.NotFound();
        var parent=await db.LiveChannelRows.AsNoTracking().SingleOrDefaultAsync(x=>x.TenantId==tenant && x.Id==channel && x.Enabled && x.AllowAds,ct);
        if(parent is null)return Results.NoContent();
        var advertising=http.RequestServices.GetService<AdvertisingDbContext>();
        var service=http.RequestServices.GetService<AdDecisionService>();
        if(advertising is null || service is null)return Results.StatusCode(503);
        var now=DateTimeOffset.UtcNow;
        var policy=await advertising.AdvertisingPolicyRows.AsNoTracking().SingleOrDefaultAsync(x=>x.TenantId==tenant && x.CenterId==parent.CenterId,ct);
        if(policy is null || !policy.Enabled || string.Equals(policy.Mode, "AdFree", StringComparison.Ordinal))return Results.NoContent();
        var actor=AudienceEntitlement.Actor(user);
        var audience=await db.LiveAudienceSessions.AsNoTracking().SingleOrDefaultAsync(x=>x.Id==session && x.TenantId==tenant && x.ChannelId==channel && x.UserId==actor && x.EndedUtc==null && x.ExpiresUtc>now,ct);
        if(audience is null)return Results.NotFound();
        string? key;int seconds;
        if(input.CueId is Guid cue)
        {
            var scheduled=await db.LiveAdBreakRows.AsNoTracking().SingleOrDefaultAsync(x=>x.Id==cue && x.ChannelId==channel && x.Status=="Scheduled" && x.StartUtc<=now && x.StartUtc>=now.AddSeconds(-10),ct);
            if(scheduled is null)return Results.NoContent();
            seconds=scheduled.DurationSeconds-(int)Math.Ceiling((now-scheduled.StartUtc).TotalSeconds);
            key=$"live-cue-{cue:N}";
        }
        else
        {
            key=BreakKey(audience.StartedUtc,now,policy.MidRollSeconds);
            seconds=policy.MaxAdSeconds;
        }
        if(key is null || seconds<1)return Results.NoContent();
        var result=await service.SelectAsync(tenant,parent.CenterId,actor,new AdRequest(session,key,"Live",null,parent.MediaKind,0,seconds),ct);
        var final=await LiveAudienceEndpoints.AuthorizeAsync(tenant,channel,session,db,access,user,http,ct);
        if(final is null || final.PublisherId!=grant.PublisherId)return Results.NotFound();
        return result is null?Results.NoContent():Results.Ok(new{result.DeliveryId,result.CreativeId,result.DurationSeconds,result.ExpiresUtc,insertion="Client",mediaAvailable=config.GetValue<bool>("LiveStreaming:Advertising:MediaEnabled"),billable=false});
    }
}
