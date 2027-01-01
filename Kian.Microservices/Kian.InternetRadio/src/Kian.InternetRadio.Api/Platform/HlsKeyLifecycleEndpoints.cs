using System.Security.Claims;
using Kian.InternetRadio.Api.Platform.Infrastructure;
using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Api.Platform;

public static class HlsKeyLifecycleEndpoints
{
    public static void Map(WebApplication app)
    {
        var g=app.MapGroup("/api/v1/media-protection/hls-keys").RequireAuthorization("PlatformAdmin").RequireRateLimiting("tenant-api");
        g.MapGet("/",List);
        g.MapPost("/{version}/stage",Stage);
        g.MapPost("/{version}/activate",Activate);
        g.MapPost("/{version}/revoke",Revoke);
        g.MapPut("/{version}/schedule",Schedule);
        g.MapPost("/{version}/emergency-revoke",EmergencyRevoke);
    }
    private static long Actor(ClaimsPrincipal user)=>long.TryParse(user.FindFirst(ClaimTypes.NameIdentifier)?.Value, System.Globalization.CultureInfo.InvariantCulture,out var id)?id:0;
    private static void Audit(LibraryDbContext db,string version,string action,long actor,DateTimeOffset now)=>
        db.HlsKeyLifecycleAudits.Add(new HlsKeyLifecycleAudit{Version=version,Action=action,ActorId=actor,CreatedUtc=now});
    private static async Task<IResult> List(LibraryDbContext db,HttpContext http,CancellationToken ct,int page=1,int size=25)
    {
        if(page is <1 or >100000 || size is <1 or >100) return Results.BadRequest();
        http.Response.Headers.CacheControl="private, no-store";
        var now=DateTimeOffset.UtcNow;
        return Results.Ok(await db.HlsKeyVersions.AsNoTracking().OrderByDescending(x=>x.CreatedUtc).ThenBy(x=>x.Version)
            .Skip((page-1)*size).Take(size).Select(x=>new {x.Version,x.Status,x.CreatedUtc,x.ActivatedUtc,x.RetiredUtc,x.RevokedUtc,x.ScheduledActivationUtc,x.ScheduledBy,x.RowVersion,
                activeSessions=db.PlaybackSessions.Count(s=>s.HlsKeyVersion==x.Version && s.EndedUtc==null && s.ExpiresUtc>now)}).ToListAsync(ct));
    }
    private static async Task<IResult> Stage(string version,LibraryDbContext db,HlsSessionEncryption encryption,IConfiguration config,ClaimsPrincipal user,CancellationToken ct)
    {
        if(!HlsKeyLifecycle.Enabled(config)) return Results.StatusCode(503);
        var actor=Actor(user);
        if(actor<=0 || !HlsSessionEncryption.ValidVersion(version) || !string.Equals(version, version.ToLowerInvariant(), StringComparison.Ordinal)) return Results.BadRequest();
        try { await encryption.ValidateMaterialAsync(version,ct); } catch(Exception) { return Results.Conflict("Key material is not available on this node."); }
        await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
        if(await db.HlsKeyVersions.AnyAsync(x=>x.Version==version,ct)) return Results.Conflict("Version already registered.");
        var now=DateTimeOffset.UtcNow;
        var row=new HlsKeyVersion{Version=version,CreatedBy=actor,CreatedUtc=now};
        db.HlsKeyVersions.Add(row); Audit(db,version,"Stage",actor,now);
        await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
        return Results.Created($"/api/v1/media-protection/hls-keys/{version}",row);
    }
    public sealed record ChangeRequest(byte[] RowVersion);
    private static async Task<IResult> Activate(string version,ChangeRequest input,LibraryDbContext db,HlsSessionEncryption encryption,
        IConfiguration config,ClaimsPrincipal user,CancellationToken ct)
    {
        if(!HlsKeyLifecycle.Enabled(config)) return Results.StatusCode(503);
        var actor=Actor(user);
        if(actor<=0 || !HlsSessionEncryption.ValidVersion(version) || !string.Equals(version, version.ToLowerInvariant(), StringComparison.Ordinal)) return Results.BadRequest();
        try { await encryption.ValidateMaterialAsync(version,ct); } catch(Exception) { return Results.Conflict("Key material is not available on this node."); }
        await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
        var row=await db.HlsKeyVersions.SingleOrDefaultAsync(x=>x.Version==version,ct);
        if(row is null) return Results.NotFound();
        if(!string.Equals(row.Status, "Staged", StringComparison.Ordinal) || input.RowVersion is null || !row.RowVersion.SequenceEqual(input.RowVersion)) return Results.Conflict();
        var now=DateTimeOffset.UtcNow;
        var previous=await db.HlsKeyVersions.SingleOrDefaultAsync(x=>x.Status=="Active",ct);
        if(previous is not null)
        {
            previous.Status="Retired"; previous.RetiredUtc=now; Audit(db,previous.Version,"Retire",actor,now);
            await db.SaveChangesAsync(ct);
        }
        row.Status="Active"; row.ActivatedUtc=now; row.ScheduledActivationUtc=null; row.ScheduledBy=null; Audit(db,version,"Activate",actor,now);
        await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
        return Results.Ok(row);
    }
    private static async Task<IResult> Revoke(string version,ChangeRequest input,LibraryDbContext db,IConfiguration config,ClaimsPrincipal user,CancellationToken ct)
    {
        if(!HlsKeyLifecycle.Enabled(config)) return Results.StatusCode(503);
        var actor=Actor(user);
        if(actor<=0 || !HlsSessionEncryption.ValidVersion(version) || !string.Equals(version, version.ToLowerInvariant(), StringComparison.Ordinal)) return Results.BadRequest();
        await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
        var row=await db.HlsKeyVersions.SingleOrDefaultAsync(x=>x.Version==version,ct);
        if(row is null) return Results.NotFound();
        if(row.Status is not ("Retired" or "Staged") || input.RowVersion is null || !row.RowVersion.SequenceEqual(input.RowVersion)) return Results.Conflict();
        var now=DateTimeOffset.UtcNow;
        if(await db.PlaybackSessions.AnyAsync(x=>x.HlsKeyVersion==version && x.EndedUtc==null && x.ExpiresUtc>now,ct))
            return Results.Conflict("Drain active sessions before revocation.");
        row.Status="Revoked"; row.RevokedUtc=now; row.ScheduledActivationUtc=null; row.ScheduledBy=null; Audit(db,version,"Revoke",actor,now);
        await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
        return Results.Ok(row);
    }
    public sealed record ScheduleRequest(byte[] RowVersion,DateTimeOffset? ActivateUtc);
    private static async Task<IResult> Schedule(string version,ScheduleRequest input,LibraryDbContext db,HlsSessionEncryption encryption,
        IConfiguration config,ClaimsPrincipal user,CancellationToken ct)
    {
        if(!HlsKeyLifecycle.Enabled(config) || !config.GetValue<bool>("MediaProtection:ScheduledKeyRotationEnabled")) return Results.StatusCode(503);
        var actor=Actor(user); var now=DateTimeOffset.UtcNow;
        if(actor<=0 || !HlsSessionEncryption.ValidVersion(version) || !string.Equals(version, version.ToLowerInvariant(), StringComparison.Ordinal) ||
            (input.ActivateUtc.HasValue && (input.ActivateUtc.Value<now.AddMinutes(2) || input.ActivateUtc.Value>now.AddDays(365)))) return Results.BadRequest();
        if(input.ActivateUtc.HasValue)
        {
            try { await encryption.ValidateMaterialAsync(version,ct); } catch(Exception) { return Results.Conflict("Key material unavailable."); }
        }
        await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
        var row=await db.HlsKeyVersions.SingleOrDefaultAsync(x=>x.Version==version,ct);
        if(row is null) return Results.NotFound();
        if(!string.Equals(row.Status, "Staged", StringComparison.Ordinal) || input.RowVersion is null || !row.RowVersion.SequenceEqual(input.RowVersion)) return Results.Conflict();
        if(input.ActivateUtc.HasValue && await db.HlsKeyVersions.AnyAsync(x=>x.Version!=version && x.Status=="Staged" && x.ScheduledActivationUtc==input.ActivateUtc,ct))
            return Results.Conflict("Activation time already reserved.");
        row.ScheduledActivationUtc=input.ActivateUtc?.ToUniversalTime();
        row.ScheduledBy=input.ActivateUtc.HasValue?actor:null;
        Audit(db,version,input.ActivateUtc.HasValue?"Schedule":"CancelSchedule",actor,now);
        await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
        return Results.Ok(row);
    }
    public sealed record EmergencyRequest(byte[] RowVersion,bool Confirm);
    private static async Task<IResult> EmergencyRevoke(string version,EmergencyRequest input,LibraryDbContext db,IConfiguration config,
        ClaimsPrincipal user,CancellationToken ct)
    {
        if(!HlsKeyLifecycle.Enabled(config) || !config.GetValue<bool>("MediaProtection:EmergencyKeyRevocationEnabled")) return Results.StatusCode(503);
        var actor=Actor(user);
        if(actor<=0 || !input.Confirm || !HlsSessionEncryption.ValidVersion(version) || !string.Equals(version, version.ToLowerInvariant(), StringComparison.Ordinal)) return Results.BadRequest();
        await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
        var row=await db.HlsKeyVersions.SingleOrDefaultAsync(x=>x.Version==version,ct);
        if(row is null) return Results.NotFound();
        if(row.Status is not ("Active" or "Retired" or "Staged") || input.RowVersion is null || !row.RowVersion.SequenceEqual(input.RowVersion)) return Results.Conflict();
        var now=DateTimeOffset.UtcNow;
        row.Status="Revoked"; row.RevokedUtc=now; row.ScheduledActivationUtc=null; row.ScheduledBy=null;
        Audit(db,version,"EmergencyRevoke",actor,now);
        var ended=await db.PlaybackSessions.Where(x=>x.HlsKeyVersion==version && x.EndedUtc==null)
            .ExecuteUpdateAsync(s=>s.SetProperty(x=>x.EndedUtc,(DateTimeOffset?)now),ct);
        await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
        return Results.Ok(new {row.Version,row.Status,row.RevokedUtc,endedSessions=ended});
    }
}
