#nullable enable
using System.Security.Claims;
using Kian.InternetRadio.Api.Tenancy;
using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Api.Platform;

internal static class LiveRuntimeEndpoints
{
    internal static void Map(RouteGroupBuilder group)
    {
        group.MapGet("/channels/{channel:guid}/runtime",Read);
    }
    // A publisher lease alone is not proof of readiness. Fresh engine observation is required.
    internal static IQueryable<LivePublisherLease> ReadyLeases(StreamingDbContext db,Guid tenant,DateTimeOffset now)
    {
        var fresh=now.AddSeconds(-12);
        return db.LivePublisherLeases.AsNoTracking().Where(x=>x.TenantId==tenant && x.ConnectionId!=null &&
            x.EndedUtc==null && x.ExpiresUtc>now && x.LastReadyUtc>=fresh && x.LastReadyUtc<=now &&
            db.LiveChannelRows.Any(c=>c.TenantId==tenant && c.Id==x.ChannelId && c.Enabled) &&
            db.LiveSourceRows.Any(s=>s.ChannelId==x.ChannelId && s.Id==x.SourceId && s.Enabled) &&
            db.LiveIngestCredentials.Any(k=>k.TenantId==tenant && k.ChannelId==x.ChannelId && k.SourceId==x.SourceId &&
                k.Id==x.CredentialId && k.RevokedUtc==null && k.ExpiresUtc>now));
    }
    private static async Task<IResult> Read(Guid tenant,Guid channel,StreamingDbContext db,TenantAccess access,
        ClaimsPrincipal user,HttpContext http,CancellationToken ct)
    {
        http.Response.Headers.CacheControl="private, no-store";
        var row=await db.LiveChannelRows.AsNoTracking().SingleOrDefaultAsync(x=>x.TenantId==tenant && x.Id==channel && x.Enabled,ct);
        if(row is null || !await access.Centers(user,tenant).AnyAsync(x=>x.PublicId==row.CenterId,ct))return Results.NotFound();
        var now=DateTimeOffset.UtcNow;
        var observation=await ReadyLeases(db,tenant,now).Where(x=>x.ChannelId==channel).Select(x=>x.LastReadyUtc).SingleOrDefaultAsync(ct);
        return Results.Ok(new {channelId=channel,status=observation.HasValue?"Online":"Offline",observedUtc=observation,
            checkedUtc=now,source="EngineReported",deliveryAvailable=false});
    }
}
