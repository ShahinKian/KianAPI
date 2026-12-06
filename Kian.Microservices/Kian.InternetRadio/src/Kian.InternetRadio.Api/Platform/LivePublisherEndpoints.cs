#nullable enable
using System.Security.Claims;
using Kian.InternetRadio.Api.Tenancy;
using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;
using Kian.InternetRadio.Api.Platform.Infrastructure;

namespace Kian.InternetRadio.Api.Platform;
internal static class LivePublisherEndpoints
{
    internal static void Map(RouteGroupBuilder group)
    {
        var g=group.MapGroup("/channels/{channel:guid}/publisher").RequireAuthorization("PlatformAdmin");
        g.MapPost("/leases",Admit);
        g.MapPut("/leases/{lease:guid}/heartbeat",Renew);
        g.MapDelete("/leases/{lease:guid}",End);
    }
    public sealed record AdmitRequest(Guid SourceId,string StreamKey);
    // Disabled by default; only explicitly configured service principals may use this control plane.
    private static long Engine(ClaimsPrincipal user,IConfiguration config)
    {
        var id=AudienceEntitlement.Actor(user);
        return config.GetValue<bool>("LiveStreaming:Engine:Enabled") && id>0 &&
            (config.GetSection("LiveStreaming:Engine:Actors").Get<long[]>()??[]).Contains(id)?id:0;
    }
    private static async Task<bool> Allowed(TenantAccess access,ClaimsPrincipal user,StreamingDbContext db,Guid tenant,Guid channel,CancellationToken ct)
    {
        var center=await db.LiveChannelRows.AsNoTracking().Where(x=>x.TenantId==tenant && x.Id==channel).Select(x=>(Guid?)x.CenterId).SingleOrDefaultAsync(ct);
        return center is Guid id && await access.Centers(user,tenant,true).AnyAsync(x=>x.PublicId==id,ct);
    }
    private static async Task<IResult> Admit(Guid tenant,Guid channel,AdmitRequest input,StreamingDbContext db,TenantAccess access,
        ClaimsPrincipal user,IConfiguration config,HttpContext http,CancellationToken ct)
    {
        http.Response.Headers.CacheControl="private, no-store";
        var engine=Engine(user,config);
        if(engine==0 || !await Allowed(access,user,db,tenant,channel,ct))return Results.NotFound();
        try
        {
            ILiveStreamingEngine service=new LiveStreamingEngine(db);
            var lease=await service.AdmitAsync(tenant,channel,input.SourceId,engine,input.StreamKey,ct);
            return lease is Guid id?Results.Ok(new {id,renewWithinSeconds=10,maximumLeaseSeconds=30}):Results.Conflict("Publisher not admitted.");
        }
        catch(DbUpdateException){return Results.Conflict();}
        catch(Exception ex) when(!ct.IsCancellationRequested && PlaybackAdmission.IsContention(ex)){return Results.Conflict();}
    }
    private static async Task<IResult> Renew(Guid tenant,Guid channel,Guid lease,StreamingDbContext db,TenantAccess access,
        ClaimsPrincipal user,IConfiguration config,HttpContext http,CancellationToken ct)
    {
        http.Response.Headers.CacheControl="private, no-store";
        var engine=Engine(user,config);
        if(engine==0 || !await Allowed(access,user,db,tenant,channel,ct))return Results.NotFound();
        try{return await new LiveStreamingEngine(db).RenewAsync(tenant,channel,lease,engine,ct)?Results.NoContent():Results.NotFound();}
        catch(DbUpdateException){return Results.Conflict();}
        catch(Exception ex) when(!ct.IsCancellationRequested && PlaybackAdmission.IsContention(ex)){return Results.Conflict();}
    }
    private static async Task<IResult> End(Guid tenant,Guid channel,Guid lease,StreamingDbContext db,TenantAccess access,ClaimsPrincipal user,
        IConfiguration config,HttpContext http,CancellationToken ct)
    {
        http.Response.Headers.CacheControl="private, no-store";
        var engine=Engine(user,config);
        // External connections must be confirmed disconnected by their supervisor.
        return engine>0 && await Allowed(access,user,db,tenant,channel,ct) && await new LiveStreamingEngine(db).EndAsync(tenant,channel,lease,engine,ct)?Results.NoContent():Results.NotFound();
    }
}
