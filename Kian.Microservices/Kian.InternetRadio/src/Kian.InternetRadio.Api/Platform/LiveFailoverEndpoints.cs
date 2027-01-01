#nullable enable
using System.Security.Claims;
using Kian.InternetRadio.Api.Tenancy;
using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Api.Platform;

internal static class LiveFailoverEndpoints
{
    internal static void Map(RouteGroupBuilder group)
    {
        group.MapGet("/channels/{channel:guid}/failover/status",Status);
        group.MapGet("/channels/{channel:guid}/failover/history",History);
    }

    private static async Task<bool> Allowed(Guid tenant,Guid channel,StreamingDbContext db,TenantAccess access,ClaimsPrincipal user,CancellationToken ct)
    {
        var center=await db.LiveChannelRows.AsNoTracking().Where(x=>x.TenantId==tenant && x.Id==channel)
            .Select(x=>(Guid?)x.CenterId).SingleOrDefaultAsync(ct);
        return center is Guid id && await access.Centers(user,tenant,true).AnyAsync(x=>x.PublicId==id,ct);
    }

    private static async Task<IResult> Status(Guid tenant,Guid channel,StreamingDbContext db,TenantAccess access,ClaimsPrincipal user,HttpContext http,CancellationToken ct)
    {
        http.Response.Headers.CacheControl="private, no-store";
        if(!await Allowed(tenant,channel,db,access,user,ct))return Results.NotFound();
        var now=DateTimeOffset.UtcNow;
        var open=await db.LivePublisherLeases.AsNoTracking().Where(x=>x.TenantId==tenant && x.ChannelId==channel &&
            x.EndedUtc==null && x.ExpiresUtc>now).Select(x=>new{x.Id,x.SourceId,x.ExpiresUtc,x.LastReadyUtc}).SingleOrDefaultAsync(ct);
        var last=await db.LivePublisherLeases.AsNoTracking().Where(x=>x.TenantId==tenant && x.ChannelId==channel && x.EndedUtc!=null)
            .OrderByDescending(x=>x.EndedUtc).Select(x=>new{x.EndReason,x.EndedUtc}).FirstOrDefaultAsync(ct);
        var ready=await LiveRuntimeEndpoints.ReadyLeases(db,tenant,now).AnyAsync(x=>x.ChannelId==channel,ct);
        var sources=await db.LiveSourceRows.AsNoTracking().Where(x=>x.ChannelId==channel)
            .OrderBy(x=>x.Priority).ThenBy(x=>x.Id).Take(16).Select(x=>new{x.Id,x.Priority,x.Protocol,x.Enabled}).ToListAsync(ct);
        var eligible=sources.Where(x=>x.Enabled && (string.Equals(x.Protocol, "RTMP", StringComparison.Ordinal) || string.Equals(x.Protocol, "SRT", StringComparison.Ordinal))).ToArray();
        var keys=await db.LiveIngestCredentials.AsNoTracking().Where(x=>x.TenantId==tenant && x.ChannelId==channel &&
            x.RevokedUtc==null && x.ExpiresUtc>now).Select(x=>x.SourceId).ToListAsync(ct);
        var candidates=eligible.Where(x=>keys.Contains(x.Id)).ToArray();
        var status=open is null?"AwaitingPublisher":"AwaitingRecovery";
        if(ready)status="Online";
        return Results.Ok(new {channel,status,
            activeSourceId=open?.SourceId,activePublisherId=open?.Id,leaseExpiresUtc=open?.ExpiresUtc,
            preferredSourceId=candidates.FirstOrDefault()?.Id,
            sources=sources.Select(x=>new{x.Id,x.Priority,x.Protocol,x.Enabled,credentialReady=keys.Contains(x.Id),
                active=open?.SourceId==x.Id,observedReady=ready && open?.SourceId==x.Id}),
            lastTermination=last,checkedUtc=now,automaticSwitchAvailable=false,standbyMediaVerified=false});
    }

    private static async Task<IResult> History(Guid tenant,Guid channel,StreamingDbContext db,TenantAccess access,ClaimsPrincipal user,HttpContext http,CancellationToken ct,int limit=50)
    {
        http.Response.Headers.CacheControl="private, no-store";
        if(limit is <1 or >100)return Results.BadRequest();
        if(!await Allowed(tenant,channel,db,access,user,ct))return Results.NotFound();
        return Results.Ok(await db.LiveFailoverEvents.AsNoTracking().Where(x=>x.TenantId==tenant && x.ChannelId==channel)
            .OrderByDescending(x=>x.OccurredUtc).ThenByDescending(x=>x.Id).Take(limit)
            .Select(x=>new{x.Id,x.Kind,x.SourceId,x.PreviousSourceId,x.PublisherLeaseId,x.PreviousPublisherLeaseId,x.OccurredUtc}).ToListAsync(ct));
    }
}
