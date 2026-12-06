#nullable enable
using System.Security.Cryptography;
using System.Text;
using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Api.Platform;

// MediaMTX external HTTP auth: publish only, short nonrenewing lease with enforced expiry.
// Dedicated private callback proxy injects the engine secret header, never the encoder.
internal static class MediaMtxAuthEndpoints
{
    internal static void Map(WebApplication app)
    {
        app.MapPost("/internal/live/mediamtx/auth",Authenticate).AllowAnonymous()
            .WithMetadata(new Microsoft.AspNetCore.Mvc.RequestSizeLimitAttribute(8192));
    }
    public sealed record AuthRequest(string? User,string? Password,string? Action,string? Path,string? Protocol,string? Id);
    internal static bool ParsePath(string? path,out Guid tenant,out Guid channel,out Guid source)
    {
        tenant=channel=source=Guid.Empty;
        if(path is null || path.Length!=103)return false;
        var parts=path.Split('/');
        return parts.Length==4 && parts[0]=="live" &&
            Guid.TryParseExact(parts[1],"N",out tenant) && tenant!=Guid.Empty &&
            Guid.TryParseExact(parts[2],"N",out channel) && channel!=Guid.Empty &&
            Guid.TryParseExact(parts[3],"N",out source) && source!=Guid.Empty &&
            path==$"live/{tenant:N}/{channel:N}/{source:N}";
    }
    private static bool AuthenticateCallback(HttpContext http,IConfiguration config)
    {
        var secret=config["LiveStreaming:MediaMtx:CallbackSecret"];
        var supplied=http.Request.Headers["X-Kian-Engine-Secret"];
        if(secret is null || secret.Length!=64 || supplied.Count!=1 || supplied[0]?.Length!=64)return false;
        if(!secret.All(char.IsAsciiHexDigit))return false;
        return CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(secret),Encoding.UTF8.GetBytes(supplied[0]!));
    }
    private static async Task<IResult> Authenticate(AuthRequest input,StreamingDbContext db,IConfiguration config,HttpContext http,CancellationToken ct)
    {
        http.Response.Headers.CacheControl="private, no-store";
        if(!config.GetValue<bool>("LiveStreaming:MediaMtx:Enabled") || !AuthenticateCallback(http,config))return Results.NotFound();
        var engine=config.GetValue<long>("LiveStreaming:MediaMtx:ActorId");
        if(engine<=0 || input.Action!="publish" || input.Protocol is not ("rtmp" or "srt") ||
            !ParsePath(input.Path,out var tenant,out var channel,out var source) || input.User!="publisher" ||
            input.Password is not {Length:64} || !Guid.TryParse(input.Id,out var connectionId) || connectionId==Guid.Empty)return Results.StatusCode(403);
        var protocol=input.Protocol=="rtmp"?"RTMP":"SRT";
        if(!await db.LiveSourceRows.AnyAsync(x=>x.Id==source && x.ChannelId==channel && x.Protocol==protocol && x.Enabled,ct))
            return Results.StatusCode(403);
        try
        {
            var lease=await new LiveStreamingEngine(db).AdmitAsync(tenant,channel,source,engine,input.Password,ct,connectionId);
            if(lease is null)return Results.StatusCode(403);
            var expires=await db.LivePublisherLeases.AsNoTracking().Where(x=>x.Id==lease.Value && x.TenantId==tenant && x.ChannelId==channel)
                .Select(x=>x.ExpiresUtc).SingleAsync(ct);
            if(expires<=DateTimeOffset.UtcNow)return Results.StatusCode(403);
            // MediaMTX >= pinned version closes the connection at expireAt.
            // No renewal via this adapter yet: encoder must reconnect and reauthorize.
            return Results.Ok(new {expireAt=expires});
        }
        catch(DbUpdateException){return Results.StatusCode(403);}
        catch(Exception ex) when(!ct.IsCancellationRequested && Infrastructure.PlaybackAdmission.IsContention(ex)){return Results.StatusCode(403);}
    }
}
