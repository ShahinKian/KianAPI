#nullable enable
using System.Security.Claims;
using Kian.InternetRadio.Api.Tenancy;
using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Api.Platform;

internal static class LiveTranscodingStatus
{
    internal static void Map(RouteGroupBuilder group)=>
        group.MapGet("/channels/{channel:guid}/transcoding/status",Read);

    private static async Task<IResult> Read(Guid tenant,Guid channel,StreamingDbContext db,TenantAccess access,
        ClaimsPrincipal user,HttpContext http,CancellationToken ct)
    {
        http.Response.Headers.CacheControl="private, no-store";
        var row=await db.LiveChannelRows.AsNoTracking().SingleOrDefaultAsync(x=>x.TenantId==tenant && x.Id==channel,ct);
        if(row is null || !await access.Centers(user,tenant,true).AnyAsync(x=>x.PublicId==row.CenterId,ct))return Results.NotFound();
        var now=DateTimeOffset.UtcNow;
        var latest=await db.LiveTranscodingLeases.AsNoTracking().Where(x=>x.TenantId==tenant && x.ChannelId==channel)
            .OrderByDescending(x=>x.StartedUtc).ThenByDescending(x=>x.Id).FirstOrDefaultAsync(ct);
        var current=latest is not null && latest.EndedUtc is null && latest.ExpiresUtc>now &&
            await LiveRuntimeEndpoints.ReadyLeases(db,tenant,now).AnyAsync(x=>x.ChannelId==channel && x.Id==latest.PublisherLeaseId,ct);
        string status;
        if(current)status="Reserved";
        else if(latest is null)status="Idle";
        else status=latest.EndedUtc is not null?"Ended":"Inactive";
        return Results.Ok(new {channel,status,
            units=current?latest!.Units:0,heartbeatUtc=latest?.HeartbeatUtc,expiresUtc=latest?.ExpiresUtc,
            endedUtc=latest?.EndedUtc,endReason=latest?.EndReason,checkedUtc=now,executionAvailable=false});
    }
}
