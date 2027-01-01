#nullable enable
using System.Security.Claims;
using Kian.InternetRadio.Api.Platform.Infrastructure;
using Kian.InternetRadio.Api.Tenancy;
using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Api.Platform;

// Client-reported diagnostic data only. Never grants access or renews a playback lease.
internal static class PlaybackQualityEndpoints
{
    internal static void Map(RouteGroupBuilder group)
    {
        group.MapPost("/sessions/{session:guid}/quality",Ingest).WithMetadata(new Microsoft.AspNetCore.Mvc.RequestSizeLimitAttribute(16384));
        group.MapGet("/centers/{center:guid}/quality/summary",Summary);
        group.MapGet("/centers/{center:guid}/quality/diagnostics",Diagnostics);
    }
    public sealed record Sample(Guid EventId,string Kind,int? DurationMilliseconds,int? BitrateKbps,int? Height,string? ErrorCode);
    public sealed record Batch(Sample[] Events);
    private static bool Valid(Sample? x)=>x is not null && x.EventId!=Guid.Empty && (x.Kind switch
    {
        "Startup" or "Buffering"=>x.DurationMilliseconds is >=1 and <=120000 && x.BitrateKbps is null && x.Height is null && x.ErrorCode is null,
        "Quality"=>x.DurationMilliseconds is null && x.BitrateKbps is >=8 and <=100000 && (x.Height is null or (>=144 and <=4320)) && x.ErrorCode is null,
        "Error"=>x.DurationMilliseconds is null && x.BitrateKbps is null && x.Height is null && x.ErrorCode is "Network" or "Decode" or "Manifest" or "License" or "Timeout" or "Unknown",
        _=>false
    });
    private static bool Same(PlaybackQualityEvent row,Sample x)=>string.Equals(row.Kind, x.Kind, StringComparison.Ordinal) && row.DurationMilliseconds==x.DurationMilliseconds &&
        row.BitrateKbps==x.BitrateKbps && row.Height==x.Height && string.Equals(row.ErrorCode, x.ErrorCode, StringComparison.Ordinal);
    private static async Task<IResult> Ingest(Guid tenant,Guid session,Batch input,LibraryDbContext db,TenantAccess access,
        ClaimsPrincipal user,HttpContext http,CancellationToken ct)
    {
        http.Response.Headers.CacheControl="private, no-store";
        var actor=AudienceEntitlement.Actor(user);
        if(actor<=0)return Results.NotFound();
        if(input.Events is null || input.Events.Length is <1 or >20 || input.Events.Any(x=>!Valid(x)) ||
            input.Events.Select(x=>x.EventId).Distinct().Count()!=input.Events.Length)return Results.BadRequest();
        try
        {
            await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
            // Shared tenant/user lock bounds concurrent ingestion and admission writes.
            if(!await PlaybackAdmission.LockAsync(db,tenant,actor,ct))return Results.Conflict("Quality ingestion busy; retry.");
            var now=DateTimeOffset.UtcNow;
            var row=await db.PlaybackSessions.AsNoTracking().SingleOrDefaultAsync(x=>x.TenantId==tenant && x.Id==session &&
                x.UserId==actor && x.EndedUtc==null && x.ExpiresUtc>now,ct);
            if(row is null || !await access.Centers(user,tenant).AnyAsync(x=>x.PublicId==row.CenterId,ct))return Results.NotFound();
            var ids=input.Events.Select(x=>x.EventId).ToArray();
            var own=db.PlaybackQualityEvents.Where(x=>x.TenantId==tenant && x.SessionId==session);
            var prior=await own.AsNoTracking().Where(x=>ids.Contains(x.EventId)).ToDictionaryAsync(x=>x.EventId,ct);
            if(input.Events.Any(x=>prior.TryGetValue(x.EventId,out var stored) && !Same(stored,x)))return Results.Conflict("Event identifier reused with different payload.");
            var fresh=input.Events.Where(x=>!prior.ContainsKey(x.EventId)).ToArray();
            if(fresh.Length>0)
            {
                if(await own.CountAsync(ct)+fresh.Length>500)return Results.Conflict("Session quality event limit reached.");
                if(fresh.Count(x=>string.Equals(x.Kind, "Startup", StringComparison.Ordinal))>1 || (fresh.Any(x=>string.Equals(x.Kind, "Startup", StringComparison.Ordinal)) && await own.AnyAsync(x=>x.Kind=="Startup",ct)))
                    return Results.Conflict("Startup already recorded.");
                await db.PlaybackQualityEvents.AddRangeAsync(fresh.Select(x=>new PlaybackQualityEvent
                {TenantId=tenant,SessionId=session,EventId=x.EventId,Kind=x.Kind,DurationMilliseconds=x.DurationMilliseconds,
                    BitrateKbps=x.BitrateKbps,Height=x.Height,ErrorCode=x.ErrorCode,ReceivedUtc=now}),ct);
                await db.SaveChangesAsync(ct);
            }
            await tx.CommitAsync(ct);
            return Results.Ok(new {accepted=fresh.Length,duplicates=prior.Count});
        }
        catch(Exception ex) when(!ct.IsCancellationRequested && PlaybackAdmission.IsContention(ex))
        {return Results.Conflict("Quality ingestion busy; retry.");}
    }
    private static async Task<IResult> Summary(Guid tenant,Guid center,LibraryDbContext db,TenantAccess access,
        ClaimsPrincipal user,HttpContext http,CancellationToken ct,int hours=24)
    {
        http.Response.Headers.CacheControl="private, no-store";
        if(!await access.Centers(user,tenant,true).AnyAsync(x=>x.PublicId==center,ct))return Results.NotFound();
        if(hours is <1 or >168)return Results.BadRequest();
        var now=DateTimeOffset.UtcNow;var since=now.AddHours(-hours);
        var query=from e in db.PlaybackQualityEvents.AsNoTracking()
            join s in db.PlaybackSessions.AsNoTracking() on new {e.TenantId,Id=e.SessionId} equals new {s.TenantId,s.Id}
            where e.TenantId==tenant && s.CenterId==center && e.ReceivedUtc>=since && e.ReceivedUtc<=now select e;
        var counts=await query.GroupBy(x=>x.Kind).Select(g=>new {kind=g.Key,count=g.LongCount(),
            durationMilliseconds=g.Sum(x=>(long?)x.DurationMilliseconds),
            averageBitrateKbps=g.Average(x=>(double?)x.BitrateKbps)}).ToListAsync(ct);
        return Results.Ok(new {fromUtc=since,toUtc=now,source="ClientReported",items=counts});
    }
    private static async Task<IResult> Diagnostics(Guid tenant,Guid center,LibraryDbContext db,TenantAccess access,
        ClaimsPrincipal user,HttpContext http,CancellationToken ct,int hours=24)
    {
        http.Response.Headers.CacheControl="private, no-store";
        if(!await access.Centers(user,tenant,true).AnyAsync(x=>x.PublicId==center,ct))return Results.NotFound();
        if(hours is <1 or >168)return Results.BadRequest();
        var now=DateTimeOffset.UtcNow;var since=now.AddHours(-hours);
        var query=from e in db.PlaybackQualityEvents.AsNoTracking()
            join s in db.PlaybackSessions.AsNoTracking() on new {e.TenantId,Id=e.SessionId} equals new {s.TenantId,s.Id}
            where e.TenantId==tenant && s.CenterId==center && e.ReceivedUtc>=since && e.ReceivedUtc<=now select e;
        var reportingSessions=await query.Select(x=>x.SessionId).Distinct().LongCountAsync(ct);
        var errorSessions=await query.Where(x=>x.Kind=="Error").Select(x=>x.SessionId).Distinct().LongCountAsync(ct);
        var bufferingSessions=await query.Where(x=>x.Kind=="Buffering").Select(x=>x.SessionId).Distinct().LongCountAsync(ct);
        var startup=await query.Where(x=>x.Kind=="Startup").GroupBy(x=>x.Kind)
            .Select(g=>new {samples=g.LongCount(),averageMilliseconds=g.Average(x=>(double?)x.DurationMilliseconds),
                minimumMilliseconds=g.Min(x=>x.DurationMilliseconds),maximumMilliseconds=g.Max(x=>x.DurationMilliseconds)})
            .SingleOrDefaultAsync(ct);
        var buffering=await query.Where(x=>x.Kind=="Buffering").GroupBy(x=>x.Kind)
            .Select(g=>new {events=g.LongCount(),totalMilliseconds=g.Sum(x=>(long?)x.DurationMilliseconds),
                averageMilliseconds=g.Average(x=>(double?)x.DurationMilliseconds)}).SingleOrDefaultAsync(ct);
        var errors=await query.Where(x=>x.Kind=="Error").GroupBy(x=>x.ErrorCode)
            .Select(g=>new {code=g.Key,count=g.LongCount()}).OrderByDescending(x=>x.count).ThenBy(x=>x.code).ToListAsync(ct);
        var quality=await query.Where(x=>x.Kind=="Quality").GroupBy(x=>x.Height)
            .Select(g=>new {height=g.Key,samples=g.LongCount(),averageBitrateKbps=g.Average(x=>(double?)x.BitrateKbps)})
            .OrderBy(x=>x.height).Take(4188).ToListAsync(ct);
        return Results.Ok(new {fromUtc=since,toUtc=now,source="ClientReported",reportingSessions,errorSessions,bufferingSessions,
            errorSessionRate=reportingSessions==0?(double?)null:(double)errorSessions/reportingSessions,
            bufferingSessionRate=reportingSessions==0?(double?)null:(double)bufferingSessions/reportingSessions,
            startup,buffering,errors,quality});
    }
}
