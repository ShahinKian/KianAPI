using System.Security.Claims;
using Kian.InternetRadio.Api.Tenancy;
using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Api.Platform;

public static class PlaybackWatermarkEndpoints
{
    public static void Map(WebApplication app)
    {
        var g=app.MapGroup("/api/v1/tenants/{tenant:guid}/playback-watermark")
            .RequireAuthorization().RequireRateLimiting("tenant-api");
        g.MapGet("/",Read);
        g.MapPut("/",Save);
        g.MapPost("/trace",Trace).RequireAuthorization("PlatformAdmin");
    }
    private static Task<bool> Allowed(TenantAccess access,ClaimsPrincipal user,Guid tenant,CancellationToken ct)=>
        access.Companies(user,true).AnyAsync(x=>x.PublicId==tenant,ct);
    private static async Task<IResult> Read(Guid tenant,LibraryDbContext db,TenantAccess access,ClaimsPrincipal user,CancellationToken ct)
    {
        if(!await Allowed(access,user,tenant,ct)) return Results.NotFound();
        var row=await db.PlaybackWatermarkPolicies.AsNoTracking().SingleOrDefaultAsync(x=>x.TenantId==tenant,ct);
        return row is null?Results.Ok(new { enabled=false,opacityPercent=35,moveIntervalSeconds=20 }):Results.Ok(row);
    }
    public sealed record Request(bool Enabled,int OpacityPercent,int MoveIntervalSeconds,byte[]? RowVersion);
    private static async Task<IResult> Save(Guid tenant,Request input,LibraryDbContext db,TenantAccess access,ClaimsPrincipal user,CancellationToken ct)
    {
        if(!await Allowed(access,user,tenant,ct)) return Results.NotFound();
        if(input.OpacityPercent is <15 or >70 || input.MoveIntervalSeconds is <10 or >60) return Results.BadRequest();
        await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
        var row=await db.PlaybackWatermarkPolicies.SingleOrDefaultAsync(x=>x.TenantId==tenant,ct);
        if(row is null ? input.RowVersion is not null : input.RowVersion is null || !row.RowVersion.SequenceEqual(input.RowVersion)) return Results.Conflict();
        if(row is null) { row=new PlaybackWatermarkPolicy{TenantId=tenant}; db.PlaybackWatermarkPolicies.Add(row); }
        row.Enabled=input.Enabled; row.OpacityPercent=input.OpacityPercent;
        row.MoveIntervalSeconds=input.MoveIntervalSeconds; row.Revision=Guid.NewGuid();
        try { await db.SaveChangesAsync(ct); await tx.CommitAsync(ct); }
        catch(DbUpdateConcurrencyException) { return Results.Conflict(); }
        return Results.Ok(row);
    }
    public sealed record TraceRequest(string Code);
    private static async Task<IResult> Trace(Guid tenant,TraceRequest input,LibraryDbContext db,TenantAccess access,
        ClaimsPrincipal user,HttpContext http,CancellationToken ct)
    {
        if(!await Allowed(access,user,tenant,ct)) return Results.NotFound();
        if(input.Code is not {Length:32} || !input.Code.All(char.IsAsciiHexDigit) ||
            !long.TryParse(user.FindFirst(ClaimTypes.NameIdentifier)?.Value, System.Globalization.CultureInfo.InvariantCulture,out var actor) || actor<=0) return Results.BadRequest();
        var code=input.Code.ToUpperInvariant();
        var session=await db.PlaybackSessions.AsNoTracking().SingleOrDefaultAsync(x=>x.TenantId==tenant && x.WatermarkCode==code,ct);
        if(session is null) return Results.NotFound();
        db.PlaybackWatermarkAudits.Add(new PlaybackWatermarkAudit{TenantId=tenant,SessionId=session.Id,ActorId=actor,CreatedUtc=DateTimeOffset.UtcNow});
        await db.SaveChangesAsync(ct);
        http.Response.Headers.CacheControl="private, no-store";
        return Results.Ok(new { session.Id,session.UserId,session.ContentId,session.AssetId,session.CenterId,
            session.StartedUtc,session.EndedUtc,session.ExpiresUtc,session.WatermarkPolicyRevision });
    }
}
