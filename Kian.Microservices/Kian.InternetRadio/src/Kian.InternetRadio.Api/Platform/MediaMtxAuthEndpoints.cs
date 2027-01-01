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
        app.MapPost("/internal/live/mediamtx/check",Check).AllowAnonymous()
            .WithMetadata(new Microsoft.AspNetCore.Mvc.RequestSizeLimitAttribute(8192));
        app.MapPost("/internal/live/mediamtx/disconnected",Disconnected).AllowAnonymous()
            .WithMetadata(new Microsoft.AspNetCore.Mvc.RequestSizeLimitAttribute(8192));
        app.MapPost("/internal/live/mediamtx/auth",Authenticate).AllowAnonymous()
            .WithMetadata(new Microsoft.AspNetCore.Mvc.RequestSizeLimitAttribute(8192));
    }
    public sealed record AuthRequest(string? User,string? Password,string? Action,string? Path,string? Protocol,string? Id);
    internal static bool ParsePath(string? path,out Guid tenant,out Guid channel,out Guid source)
    {
        tenant=channel=source=Guid.Empty;
        if(path is null || path.Length!=103)return false;
        var parts=path.Split('/');
        return parts.Length==4 && string.Equals(parts[0], "live", StringComparison.Ordinal) &&
            Guid.TryParseExact(parts[1],"N",out tenant) && tenant!=Guid.Empty &&
            Guid.TryParseExact(parts[2],"N",out channel) && channel!=Guid.Empty &&
            Guid.TryParseExact(parts[3],"N",out source) && source!=Guid.Empty &&
            string.Equals(path, $"live/{tenant:N}/{channel:N}/{source:N}", StringComparison.Ordinal);
    }
    private static bool AuthenticateCallback(HttpContext http,IConfiguration config)
    {
        var secret=config["LiveStreaming:MediaMtx:CallbackSecret"];
        var supplied=http.Request.Headers["X-Kian-Engine-Secret"];
        if(secret is null || secret.Length!=64 || supplied.Count!=1 || supplied[0]?.Length!=64)return false;
        if(!secret.All(char.IsAsciiHexDigit))return false;
        return CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(secret),Encoding.UTF8.GetBytes(supplied[0]!));
    }
    private static async Task<IResult> Disconnected(CheckRequest input,StreamingDbContext db,IConfiguration config,HttpContext http,CancellationToken ct)
    {
        http.Response.Headers.CacheControl="private, no-store";
        if(!config.GetValue<bool>("LiveStreaming:MediaMtx:Enabled") ||
            !config.GetValue<bool>("LiveStreaming:Failover:DisconnectRecoveryEnabled") ||
            !AuthenticateCallback(http,config))return Results.NotFound();
        var engine=config.GetValue<long>("LiveStreaming:MediaMtx:ActorId");
        if(engine<=0 || input.Ready || !ParsePath(input.Path,out var tenant,out var channel,out var source) ||
            !Guid.TryParse(input.Id,out var connection) || connection==Guid.Empty)return Results.StatusCode(403);
        return await LiveFailover.ConfirmDisconnectedAsync(db,tenant,channel,source,connection,engine,ct)?Results.NoContent():Results.StatusCode(403);
    }
    public sealed record CheckRequest(string? Path,string? Id,bool Ready=false);
    private static async Task<IResult> Check(CheckRequest input,StreamingDbContext db,IConfiguration config,HttpContext http,CancellationToken ct)
    {
        http.Response.Headers.CacheControl="private, no-store";
        if(!config.GetValue<bool>("LiveStreaming:MediaMtx:Enabled") || !AuthenticateCallback(http,config))return Results.NotFound();
        var engine=config.GetValue<long>("LiveStreaming:MediaMtx:ActorId");
        if(engine<=0 || !ParsePath(input.Path,out var tenant,out var channel,out var source) ||
            !Guid.TryParse(input.Id,out var connection) || connection==Guid.Empty)return Results.StatusCode(403);
        var now=DateTimeOffset.UtcNow;
        var eligible=db.LivePublisherLeases.Where(x=>x.TenantId==tenant && x.ChannelId==channel &&
            x.SourceId==source && x.ConnectionId==connection && x.EngineActorId==engine && x.EndedUtc==null && x.ExpiresUtc>now &&
            db.LiveIngestCredentials.Any(k=>k.Id==x.CredentialId && k.TenantId==tenant && k.ChannelId==channel && k.SourceId==source &&
                k.RevokedUtc==null && k.ExpiresUtc>now) &&
            db.LiveChannelRows.Any(c=>c.TenantId==tenant && c.Id==channel && c.Enabled) &&
            db.LiveSourceRows.Any(s=>s.ChannelId==channel && s.Id==source && s.Enabled));
        // Server receipt time only; null explicitly clears readiness. Never extends the hard lease deadline.
        var changed=await eligible.ExecuteUpdateAsync(s=>s.SetProperty(x=>x.LastReadyUtc,input.Ready?(DateTimeOffset?)now:null),ct);
        return changed==1?Results.NoContent():Results.StatusCode(403);
    }
    private static async Task<IResult> Authenticate(AuthRequest input,StreamingDbContext db,IConfiguration config,HttpContext http,CancellationToken ct)
    {
        http.Response.Headers.CacheControl="private, no-store";
        if(!config.GetValue<bool>("LiveStreaming:MediaMtx:Enabled") || !AuthenticateCallback(http,config))return Results.NotFound();
        if(string.Equals(input.Action, "read", StringComparison.Ordinal))
        {
            if(string.Equals(input.Protocol, "rtmp", StringComparison.Ordinal) && input.User?.StartsWith("kian-transcoder-",StringComparison.Ordinal)==true)
            {
                var secret=config["LiveStreaming:Transcoding:RelaySecret"];
                var parts=input.User.Split('-');
                if(!config.GetValue<bool>("LiveStreaming:Transcoding:ProbeEnabled") || parts.Length!=4 ||
                    !Guid.TryParseExact(parts[2],"N",out var lease) || !Guid.TryParseExact(parts[3],"N",out var worker) ||
                    secret is not {Length:64} || !secret.All(char.IsAsciiHexDigit) || input.Password is not {Length:64} ||
                    !CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(secret),Encoding.UTF8.GetBytes(input.Password)) ||
                    !ParsePath(input.Path,out var t,out var ch,out var src))return Results.StatusCode(403);
                var deadline=await new LiveTranscodingAdmission(db).RelayDeadlineAsync(t,ch,src,lease,worker,ct);
                if(deadline is null)return Results.StatusCode(403);
                var cap=DateTimeOffset.UtcNow.AddSeconds((config.GetValue<bool>("LiveStreaming:Transcoding:RollingProbeEnabled") || config.GetValue<bool>("LiveStreaming:Transcoding:VideoProbeEnabled") || config.GetValue<bool>("LiveStreaming:Recording:SequentialCaptureEnabled"))?25:10);
                return Results.Ok(new {expireAt=deadline.Value<cap?deadline.Value:cap});
            }
            var readSecret=config["LiveStreaming:Hls:OriginSecret"];
            if(!config.GetValue<bool>("LiveStreaming:Hls:Enabled") || !string.Equals(input.Protocol, "hls", StringComparison.Ordinal) || !string.Equals(input.User, "kian-reader", StringComparison.Ordinal) ||
                readSecret is not {Length:64} || !readSecret.All(char.IsAsciiHexDigit) || input.Password is not {Length:64} ||
                !CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(readSecret),Encoding.UTF8.GetBytes(input.Password)) ||
                !ParsePath(input.Path,out var readTenant,out var readChannel,out var readSource))return Results.StatusCode(403);
            var ready=await LiveRuntimeEndpoints.ReadyLeases(db,readTenant,DateTimeOffset.UtcNow)
                .AnyAsync(x=>x.ChannelId==readChannel && x.SourceId==readSource,ct);
            return ready?Results.Ok():Results.StatusCode(403);
        }
        var engine=config.GetValue<long>("LiveStreaming:MediaMtx:ActorId");
        if(engine<=0 || !string.Equals(input.Action, "publish", StringComparison.Ordinal) || input.Protocol is not ("rtmp" or "srt") ||
            !ParsePath(input.Path,out var tenant,out var channel,out var source) || !string.Equals(input.User, "publisher", StringComparison.Ordinal) ||
            input.Password is not {Length:64} || !Guid.TryParse(input.Id,out var connectionId) || connectionId==Guid.Empty)return Results.StatusCode(403);
        var protocol=string.Equals(input.Protocol, "rtmp", StringComparison.Ordinal)?"RTMP":"SRT";
        if(!await db.LiveSourceRows.AnyAsync(x=>x.Id==source && x.ChannelId==channel && x.Protocol==protocol && x.Enabled,ct))
            return Results.StatusCode(403);
        try
        {
            // Longer fixed windows are opt-in and require a separately supervised watchdog.
            var seconds=config.GetValue("LiveStreaming:MediaMtx:WindowSeconds",30);
            var supervised=config.GetValue<bool>("LiveStreaming:MediaMtx:SupervisedLongWindowEnabled");
            if(!PublisherWindowPolicy.Valid(seconds,true,supervised))return Results.StatusCode(503);
            var lease=await new LiveStreamingEngine(db).AdmitAsync(tenant,channel,source,engine,input.Password,ct,connectionId,seconds,supervised);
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
