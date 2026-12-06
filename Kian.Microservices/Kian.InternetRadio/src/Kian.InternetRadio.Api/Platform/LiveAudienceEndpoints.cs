#nullable enable
using System.Security.Claims;
using Kian.InternetRadio.Api.Tenancy;
using Kian.InternetRadio.DataAccess.Platform;
using Kian.InternetRadio.Api.Platform.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Api.Platform;

// Reservation control plane only; no media URL or delivery entitlement is issued.
internal static class LiveAudienceEndpoints
{
    internal static void Map(RouteGroupBuilder group)
    {
        var g=group.MapGroup("/channels/{channel:guid}/audience");
        g.MapPost("/sessions",Start);
        g.MapPut("/sessions/{session:guid}/heartbeat",Renew);
        g.MapPost("/sessions/{session:guid}/recover",Recover);
        g.MapDelete("/sessions/{session:guid}",End);
        g.MapGet("/summary",Summary);
        g.MapGet("/sessions/{session:guid}/authorization",Authorization);
    }
    private static IQueryable<LiveAudienceSession> Active(StreamingDbContext db,Guid tenant,DateTimeOffset now)=>
        db.LiveAudienceSessions.Where(x=>x.TenantId==tenant && x.EndedUtc==null && x.ExpiresUtc>now);
    private static async Task<LiveChannel?> Channel(StreamingDbContext db,TenantAccess access,ClaimsPrincipal user,Guid tenant,Guid channel,bool owner,CancellationToken ct)
    {
        var row=await db.LiveChannelRows.AsNoTracking().SingleOrDefaultAsync(x=>x.TenantId==tenant && x.Id==channel,ct);
        return row is not null && await access.Centers(user,tenant,owner).AnyAsync(x=>x.PublicId==row.CenterId,ct)?row:null;
    }
    private static async Task<IResult> Start(Guid tenant,Guid channel,StreamingDbContext db,TenantAccess access,ClaimsPrincipal user,HttpContext http,CancellationToken ct)
    {
        http.Response.Headers.CacheControl="private, no-store";
        var actor=AudienceEntitlement.Actor(user);
        if(actor<=0)return Results.NotFound();
        try
        {
            await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
            if(!await LiveAudienceQuota.LockAsync(db,tenant,ct))return Results.Conflict("Live audience admission busy.");
            var row=await Channel(db,access,user,tenant,channel,false,ct);
            var now=DateTimeOffset.UtcNow;
            if(row is not {Enabled:true})return Results.NotFound();
            var classroomEnd=await ClassroomLiveEndpoints.UntilAsync(row,user,http,now,ct);
            if(classroomEnd is null)return Results.NotFound();
            var publisher=await LiveRuntimeEndpoints.ReadyLeases(db,tenant,now).Where(x=>x.ChannelId==channel)
                .Select(x=>new {x.Id,x.ExpiresUtc}).SingleOrDefaultAsync(ct);
            if(publisher is null)return Results.NotFound();
            if(await LiveAudienceQuota.CheckAsync(db,http,tenant,now,true,ct) is IResult denied)return denied;
            var active=Active(db,tenant,now);
            if(await active.CountAsync(x=>x.UserId==actor,ct)>=3 ||
                await active.CountAsync(x=>x.ChannelId==channel,ct)>=(row.MaxConcurrentViewers??1000))
                return Results.Conflict("Audience capacity reached.");
            var session=new LiveAudienceSession{TenantId=tenant,ChannelId=channel,UserId=actor,PublisherLeaseId=publisher.Id,StartedUtc=now,ExpiresUtc=now.AddSeconds(30)};
            if(session.ExpiresUtc>publisher.ExpiresUtc)session.ExpiresUtc=publisher.ExpiresUtc;
            if(session.ExpiresUtc>classroomEnd.Value)session.ExpiresUtc=classroomEnd.Value;
            db.LiveAudienceSessions.Add(session);await db.SaveChangesAsync(ct);await tx.CommitAsync(ct);
            return Results.Ok(new {session.Id,session.ExpiresUtc,renewWithinSeconds=10,deliveryAvailable=false});
        }
        catch(DbUpdateConcurrencyException){return Results.Conflict();}
        catch(Exception ex) when(!ct.IsCancellationRequested && PlaybackAdmission.IsContention(ex)){return Results.Conflict();}
    }
    private static async Task<IResult> Renew(Guid tenant,Guid channel,Guid session,StreamingDbContext db,TenantAccess access,ClaimsPrincipal user,HttpContext http,CancellationToken ct)
    {
        http.Response.Headers.CacheControl="private, no-store";
        var actor=AudienceEntitlement.Actor(user);
        if(actor<=0)return Results.NotFound();
        try
        {
            await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
            if(!await LiveAudienceQuota.LockAsync(db,tenant,ct))return Results.Conflict("Live audience admission busy.");
            var parent=await Channel(db,access,user,tenant,channel,false,ct);
            var now=DateTimeOffset.UtcNow;
            if(parent is not {Enabled:true})return Results.NotFound();
            var classroomEnd=await ClassroomLiveEndpoints.UntilAsync(parent,user,http,now,ct);
            if(classroomEnd is null)return Results.NotFound();
            var row=await Active(db,tenant,now).SingleOrDefaultAsync(x=>x.ChannelId==channel && x.Id==session && x.UserId==actor,ct);
            if(row is null || row.PublisherLeaseId is null)return Results.NotFound();
            var publisher=await LiveRuntimeEndpoints.ReadyLeases(db,tenant,now).Where(x=>x.ChannelId==channel && x.Id==row.PublisherLeaseId)
                .Select(x=>new {x.Id,x.ExpiresUtc}).SingleOrDefaultAsync(ct);
            if(publisher is null)return Results.NotFound();
            if(await LiveAudienceQuota.CheckAsync(db,http,tenant,now,false,ct) is IResult denied)return denied;
            if(await Active(db,tenant,now).CountAsync(x=>x.ChannelId==channel,ct)>(parent.MaxConcurrentViewers??1000))return Results.Conflict();
            row.ExpiresUtc=now.AddSeconds(30);
            if(row.ExpiresUtc>publisher.ExpiresUtc)row.ExpiresUtc=publisher.ExpiresUtc;
            if(row.ExpiresUtc>classroomEnd.Value)row.ExpiresUtc=classroomEnd.Value;
            await db.SaveChangesAsync(ct);await tx.CommitAsync(ct);return Results.Ok(new {row.Id,row.ExpiresUtc,deliveryAvailable=false});
        }
        catch(DbUpdateConcurrencyException){return Results.Conflict();}
        catch(Exception ex) when(!ct.IsCancellationRequested && PlaybackAdmission.IsContention(ex)){return Results.Conflict();}
    }
    // Explicit recovery of a still-active audience session, not a bypass of expired entitlement.
    private static async Task<IResult> Recover(Guid tenant,Guid channel,Guid session,StreamingDbContext db,TenantAccess access,
        ClaimsPrincipal user,HttpContext http,IConfiguration config,CancellationToken ct)
    {
        http.Response.Headers.CacheControl="private, no-store";
        if(!config.GetValue<bool>("LiveStreaming:Failover:AudienceRecoveryEnabled"))return Results.NotFound();
        var actor=AudienceEntitlement.Actor(user);
        if(actor<=0)return Results.NotFound();
        try
        {
            await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
            if(!await LiveAudienceQuota.LockAsync(db,tenant,ct))return Results.Conflict();
            var parent=await Channel(db,access,user,tenant,channel,false,ct);
            var now=DateTimeOffset.UtcNow;
            if(parent is not {Enabled:true})return Results.NotFound();
            var classroomEnd=await ClassroomLiveEndpoints.UntilAsync(parent,user,http,now,ct);
            if(classroomEnd is null)return Results.NotFound();
            var row=await Active(db,tenant,now).SingleOrDefaultAsync(x=>x.ChannelId==channel && x.Id==session && x.UserId==actor,ct);
            if(row is null || row.PublisherLeaseId is null)return Results.NotFound();
            var next=await LiveRuntimeEndpoints.ReadyLeases(db,tenant,now).Where(x=>x.ChannelId==channel)
                .Select(x=>new{x.Id,x.ExpiresUtc}).SingleOrDefaultAsync(ct);
            if(next is null || next.Id==row.PublisherLeaseId)return Results.Conflict("No replacement publisher ready.");
            if(await LiveAudienceQuota.CheckAsync(db,http,tenant,now,false,ct) is IResult denied)return denied;
            if(await Active(db,tenant,now).CountAsync(x=>x.ChannelId==channel,ct)>(parent.MaxConcurrentViewers??1000))return Results.Conflict();
            row.PublisherLeaseId=next.Id;
            row.ExpiresUtc=now.AddSeconds(30);
            if(row.ExpiresUtc>next.ExpiresUtc)row.ExpiresUtc=next.ExpiresUtc;
            if(row.ExpiresUtc>classroomEnd.Value)row.ExpiresUtc=classroomEnd.Value;
            await db.SaveChangesAsync(ct);await tx.CommitAsync(ct);
            return Results.Ok(new{row.Id,row.ExpiresUtc,requiresPlaylistReload=true,deliveryAvailable=false});
        }
        catch(DbUpdateConcurrencyException){return Results.Conflict();}
        catch(Exception ex) when(!ct.IsCancellationRequested && PlaybackAdmission.IsContention(ex)){return Results.Conflict();}
    }
    private static async Task<IResult> End(Guid tenant,Guid channel,Guid session,StreamingDbContext db,ClaimsPrincipal user,HttpContext http,CancellationToken ct)
    {
        http.Response.Headers.CacheControl="private, no-store";
        var actor=AudienceEntitlement.Actor(user);
        if(actor<=0)return Results.NotFound();
        var changed=await db.LiveAudienceSessions.Where(x=>x.TenantId==tenant && x.ChannelId==channel && x.Id==session && x.UserId==actor && x.EndedUtc==null)
            .ExecuteUpdateAsync(s=>s.SetProperty(x=>x.EndedUtc,(DateTimeOffset?)DateTimeOffset.UtcNow),ct);
        return changed==1?Results.NoContent():Results.NotFound();
    }
    private static async Task<IResult> Authorization(Guid tenant,Guid channel,Guid session,StreamingDbContext db,TenantAccess access,ClaimsPrincipal user,HttpContext http,CancellationToken ct)
    {
        http.Response.Headers.CacheControl="private, no-store";
        var grant=await AuthorizeAsync(tenant,channel,session,db,access,user,http,ct);
        if(grant is not null)return Results.Ok(new {reservationAuthorized=true,grant.ExpiresUtc,deliveryAvailable=false});
        var actor=AudienceEntitlement.Actor(user);
        var now=DateTimeOffset.UtcNow;
        if(actor>0 && await Channel(db,access,user,tenant,channel,false,ct) is {Enabled:true,ClassroomOnly:false} &&
            await Active(db,tenant,now).AnyAsync(x=>x.ChannelId==channel && x.Id==session && x.UserId==actor,ct) &&
            await LiveAudienceQuota.CheckAsync(db,http,tenant,now,false,ct) is IResult denied)return denied;
        return Results.NotFound();
    }
    internal sealed record DeliveryGrant(Guid PublisherId,Guid SourceId,DateTimeOffset ExpiresUtc);
    internal static async Task<DeliveryGrant?> AuthorizeAsync(Guid tenant,Guid channel,Guid session,StreamingDbContext db,TenantAccess access,ClaimsPrincipal user,HttpContext http,CancellationToken ct)
    {
        var actor=AudienceEntitlement.Actor(user);
        if(actor<=0)return null;
        var parent=await Channel(db,access,user,tenant,channel,false,ct);
        if(parent is not {Enabled:true})return null;
        var now=DateTimeOffset.UtcNow;
        var classroomEnd=await ClassroomLiveEndpoints.UntilAsync(parent,user,http,now,ct);
        if(classroomEnd is null)return null;
        var row=await Active(db,tenant,now).AsNoTracking().SingleOrDefaultAsync(x=>x.ChannelId==channel && x.Id==session && x.UserId==actor,ct);
        if(row is null || row.PublisherLeaseId is null)return null;
        var publisher=await LiveRuntimeEndpoints.ReadyLeases(db,tenant,now).Where(x=>x.ChannelId==channel && x.Id==row.PublisherLeaseId)
            .Select(x=>new {x.Id,x.SourceId,x.ExpiresUtc}).SingleOrDefaultAsync(ct);
        if(publisher is null || await LiveAudienceQuota.CheckAsync(db,http,tenant,now,false,ct) is not null ||
            await Active(db,tenant,now).CountAsync(x=>x.ChannelId==channel,ct)>(parent.MaxConcurrentViewers??1000))return null;
        var expires=row.ExpiresUtc<publisher.ExpiresUtc?row.ExpiresUtc:publisher.ExpiresUtc;
        return new DeliveryGrant(publisher.Id,publisher.SourceId,expires<classroomEnd.Value?expires:classroomEnd.Value);
    }
    private static async Task<IResult> Summary(Guid tenant,Guid channel,StreamingDbContext db,TenantAccess access,ClaimsPrincipal user,HttpContext http,CancellationToken ct)
    {
        http.Response.Headers.CacheControl="private, no-store";
        var row=await Channel(db,access,user,tenant,channel,true,ct);
        if(row is null)return Results.NotFound();
        var now=DateTimeOffset.UtcNow;
        var active=Active(db,tenant,now).Where(x=>x.ChannelId==channel);
        var count=await active.CountAsync(ct);
        var users=await active.Select(x=>x.UserId).Distinct().CountAsync(ct);
        return Results.Ok(new {activeSessions=count,distinctUsers=users,capacity=row.MaxConcurrentViewers??1000,checkedUtc=now,deliveryAvailable=false});
    }
}
