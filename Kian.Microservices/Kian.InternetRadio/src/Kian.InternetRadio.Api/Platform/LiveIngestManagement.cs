#nullable enable
using System.Security.Claims;
using System.Security.Cryptography;
using Kian.InternetRadio.Api.Tenancy;
using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Api.Platform;

internal static class LiveIngestManagement
{
    internal static void Map(RouteGroupBuilder group)
    {
        var g=group.MapGroup("/channels/{channel:guid}");
        g.MapGet("/sources",Sources).RequireAuthorization("PlatformAdmin");
        g.MapGet("/outputs",Outputs).RequireAuthorization("PlatformAdmin");
        g.MapPut("/sources/{source:guid}",UpdateSource).RequireAuthorization("PlatformAdmin");
        g.MapPut("/outputs/{output:guid}",UpdateOutput).RequireAuthorization("PlatformAdmin");
        g.MapPost("/sources/{source:guid}/credential",Rotate);
        g.MapDelete("/sources/{source:guid}/credential",Revoke);
        g.MapGet("/sources/{source:guid}/credential",Credential);
    }
    public sealed record SourceRequest(string Protocol,string EndpointRef,string SecretRef,int Priority,bool Enabled,byte[]? RowVersion);
    public sealed record OutputRequest(string Protocol,string PlaybackKey,int? Width,int? Height,int? BitrateKbps,bool Enabled,byte[]? RowVersion);
    public sealed record RotateRequest(int ValidDays,byte[]? RowVersion);
    // Opaque operator-defined aliases, not URLs, connection strings or plaintext credentials.
    private static bool Alias(string? value,int max,bool empty=false)=>value is not null && value.Length<=max &&
        (empty || value.Length>0) && value.All(c=>char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.');
    private static bool Valid(SourceRequest x)=>x.Protocol is "RTMP" or "SRT" or "HLS" or "RTSP" or "Icecast" &&
        Alias(x.EndpointRef,128) && Alias(x.SecretRef,128,true) && x.Priority is >=0 and <=1000;
    private static bool Valid(OutputRequest x)=>x.Protocol is "HLS" or "DASH" or "WebRTC" or "Icecast" &&
        Alias(x.PlaybackKey,128) && (x.Width is null or (>=1 and <=7680)) &&
        (x.Height is null or (>=1 and <=4320)) && (x.BitrateKbps is null or (>=8 and <=100000));
    private static async Task<LiveChannel?> Channel(Guid tenant,Guid channel,StreamingDbContext db,TenantAccess access,ClaimsPrincipal user,CancellationToken ct)
    {
        var row=await db.LiveChannelRows.AsNoTracking().SingleOrDefaultAsync(x=>x.TenantId==tenant && x.Id==channel,ct);
        return row is not null && await access.Centers(user,tenant,true).AnyAsync(x=>x.PublicId==row.CenterId,ct)?row:null;
    }
    internal static async Task<IResult> CreateSource(Guid tenant,Guid channel,SourceRequest input,StreamingDbContext db,TenantAccess access,ClaimsPrincipal user,CancellationToken ct)
    {
        if(!Valid(input) || input.RowVersion is not null)return Results.BadRequest();
        await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
        var parent=await Channel(tenant,channel,db,access,user,ct);
        if(parent is null)return Results.NotFound();
        if(!string.Equals(parent.Status, "Offline", StringComparison.Ordinal))return Results.Conflict();
        if(await db.LiveSourceRows.CountAsync(x=>x.ChannelId==channel,ct)>=16)return Results.Conflict();
        var row=new LiveSource{ChannelId=channel,Protocol=input.Protocol,EndpointRef=input.EndpointRef,SecretRef=input.SecretRef,Priority=input.Priority,Enabled=input.Enabled};
        db.LiveSourceRows.Add(row);await db.SaveChangesAsync(ct);await tx.CommitAsync(ct);
        return Results.Ok(new {row.Id,row.RowVersion});
    }
    internal static async Task<IResult> CreateOutput(Guid tenant,Guid channel,OutputRequest input,StreamingDbContext db,TenantAccess access,ClaimsPrincipal user,CancellationToken ct)
    {
        if(!Valid(input) || input.RowVersion is not null)return Results.BadRequest();
        await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
        var parent=await Channel(tenant,channel,db,access,user,ct);
        if(parent is null)return Results.NotFound();
        if(!string.Equals(parent.Status, "Offline", StringComparison.Ordinal) || (string.Equals(parent.MediaKind, "Audio", StringComparison.Ordinal) && (input.Width!=null || input.Height!=null)))return Results.Conflict();
        if(await db.LiveOutputRows.CountAsync(x=>x.ChannelId==channel,ct)>=16)return Results.Conflict();
        var row=new LiveOutput{ChannelId=channel,Protocol=input.Protocol,PlaybackKey=input.PlaybackKey,Width=input.Width,Height=input.Height,BitrateKbps=input.BitrateKbps,Enabled=input.Enabled};
        db.LiveOutputRows.Add(row);await db.SaveChangesAsync(ct);await tx.CommitAsync(ct);
        return Results.Ok(new {row.Id,row.RowVersion});
    }
    private static async Task<IResult> Sources(Guid tenant,Guid channel,StreamingDbContext db,TenantAccess access,ClaimsPrincipal user,HttpContext http,CancellationToken ct)
    {
        http.Response.Headers.CacheControl="private, no-store";
        if(await Channel(tenant,channel,db,access,user,ct) is null)return Results.NotFound();
        var rows=await db.LiveSourceRows.AsNoTracking().Where(x=>x.ChannelId==channel).OrderBy(x=>x.Priority).ThenBy(x=>x.Id)
            .Take(16).Select(x=>new {x.Id,x.Protocol,x.Priority,x.Enabled,x.RowVersion}).ToListAsync(ct);
        return Results.Ok(rows);
    }
    private static async Task<IResult> Outputs(Guid tenant,Guid channel,StreamingDbContext db,TenantAccess access,ClaimsPrincipal user,HttpContext http,CancellationToken ct)
    {
        http.Response.Headers.CacheControl="private, no-store";
        if(await Channel(tenant,channel,db,access,user,ct) is null)return Results.NotFound();
        var rows=await db.LiveOutputRows.AsNoTracking().Where(x=>x.ChannelId==channel).OrderBy(x=>x.Id)
            .Take(16).Select(x=>new {x.Id,x.Protocol,x.Width,x.Height,x.BitrateKbps,x.Enabled,x.RowVersion}).ToListAsync(ct);
        return Results.Ok(rows);
    }
    private static async Task<IResult> UpdateSource(Guid tenant,Guid channel,Guid source,SourceRequest input,StreamingDbContext db,TenantAccess access,ClaimsPrincipal user,HttpContext http,CancellationToken ct)
    {
        http.Response.Headers.CacheControl="private, no-store";
        if(!Valid(input) || input.RowVersion is not {Length:8})return Results.BadRequest();
        await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
        var parent=await Channel(tenant,channel,db,access,user,ct);
        if(parent is null)return Results.NotFound();
        var row=await db.LiveSourceRows.SingleOrDefaultAsync(x=>x.ChannelId==channel && x.Id==source,ct);
        if(row is null)return Results.NotFound();
        if(!string.Equals(parent.Status, "Offline", StringComparison.Ordinal) || !string.Equals(row.Protocol, input.Protocol, StringComparison.Ordinal) || !row.RowVersion.SequenceEqual(input.RowVersion))return Results.Conflict();
        // Changes to the ingest endpoint invalidate existing credentials.
        if(!input.Enabled || !string.Equals(row.EndpointRef, input.EndpointRef, StringComparison.Ordinal) || !string.Equals(row.SecretRef, input.SecretRef, StringComparison.Ordinal))
            await db.LiveIngestCredentials.Where(x=>x.TenantId==tenant && x.ChannelId==channel && x.SourceId==source && x.RevokedUtc==null)
                .ExecuteUpdateAsync(x=>x.SetProperty(y=>y.RevokedUtc,(DateTimeOffset?)DateTimeOffset.UtcNow),ct);
        row.EndpointRef=input.EndpointRef;row.SecretRef=input.SecretRef;row.Priority=input.Priority;row.Enabled=input.Enabled;
        try{await db.SaveChangesAsync(ct);await tx.CommitAsync(ct);}catch(DbUpdateConcurrencyException){return Results.Conflict();}
        return Results.Ok(new {row.Id,row.RowVersion});
    }
    private static async Task<IResult> UpdateOutput(Guid tenant,Guid channel,Guid output,OutputRequest input,StreamingDbContext db,TenantAccess access,ClaimsPrincipal user,HttpContext http,CancellationToken ct)
    {
        http.Response.Headers.CacheControl="private, no-store";
        if(!Valid(input) || input.RowVersion is not {Length:8})return Results.BadRequest();
        await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
        var parent=await Channel(tenant,channel,db,access,user,ct);
        if(parent is null)return Results.NotFound();
        var row=await db.LiveOutputRows.SingleOrDefaultAsync(x=>x.ChannelId==channel && x.Id==output,ct);
        if(row is null)return Results.NotFound();
        if(!string.Equals(parent.Status, "Offline", StringComparison.Ordinal) || !string.Equals(row.Protocol, input.Protocol, StringComparison.Ordinal) || !row.RowVersion.SequenceEqual(input.RowVersion) ||
            (string.Equals(parent.MediaKind, "Audio", StringComparison.Ordinal) && (input.Width!=null || input.Height!=null)))return Results.Conflict();
        row.PlaybackKey=input.PlaybackKey;row.Width=input.Width;row.Height=input.Height;row.BitrateKbps=input.BitrateKbps;row.Enabled=input.Enabled;
        try{await db.SaveChangesAsync(ct);await tx.CommitAsync(ct);}catch(DbUpdateConcurrencyException){return Results.Conflict();}
        return Results.Ok(new {row.Id,row.RowVersion});
    }
    private static IQueryable<LiveIngestCredential> Active(StreamingDbContext db,Guid tenant,Guid channel,Guid source)=>
        db.LiveIngestCredentials.Where(x=>x.TenantId==tenant && x.ChannelId==channel && x.SourceId==source && x.RevokedUtc==null);
    private static async Task<IResult> Rotate(Guid tenant,Guid channel,Guid source,RotateRequest input,StreamingDbContext db,TenantAccess access,ClaimsPrincipal user,HttpContext http,CancellationToken ct)
    {
        http.Response.Headers.CacheControl="private, no-store";
        var actor=AudienceEntitlement.Actor(user);
        if(actor<=0 || await Channel(tenant,channel,db,access,user,ct) is null)return Results.NotFound();
        if(input.ValidDays is <1 or >90 || (input.RowVersion is not null && input.RowVersion.Length!=8))return Results.BadRequest();
        await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
        var parent=await Channel(tenant,channel,db,access,user,ct);
        if(parent is not {Enabled:true} || !await db.LiveSourceRows.AnyAsync(x=>x.ChannelId==channel && x.Id==source && x.Enabled && (x.Protocol=="RTMP" || x.Protocol=="SRT"),ct))return Results.NotFound();
        var current=await Active(db,tenant,channel,source).SingleOrDefaultAsync(ct);
        if(current is null?input.RowVersion is not null:input.RowVersion is null || !current.RowVersion.SequenceEqual(input.RowVersion))return Results.Conflict();
        var now=DateTimeOffset.UtcNow;
        var secret=RandomNumberGenerator.GetBytes(32);
        try
        {
            if(current is not null){current.RevokedUtc=now;await db.SaveChangesAsync(ct);}
            var row=new LiveIngestCredential{TenantId=tenant,ChannelId=channel,SourceId=source,Digest=SHA256.HashData(secret),
                CreatedUtc=now,ExpiresUtc=now.AddDays(input.ValidDays),ActorId=actor};
            db.LiveIngestCredentials.Add(row);await db.SaveChangesAsync(ct);await tx.CommitAsync(ct);
            return Results.Ok(new {row.Id,row.ExpiresUtc,row.RowVersion,streamKey=Convert.ToHexString(secret).ToLowerInvariant()});
        }
        catch(DbUpdateException){return Results.Conflict();}
        finally{CryptographicOperations.ZeroMemory(secret);}
    }
    private static async Task<IResult> Revoke(Guid tenant,Guid channel,Guid source,StreamingDbContext db,TenantAccess access,ClaimsPrincipal user,HttpContext http,CancellationToken ct)
    {
        http.Response.Headers.CacheControl="private, no-store";
        if(await Channel(tenant,channel,db,access,user,ct) is null)return Results.NotFound();
        var count=await Active(db,tenant,channel,source).ExecuteUpdateAsync(x=>x.SetProperty(y=>y.RevokedUtc,(DateTimeOffset?)DateTimeOffset.UtcNow),ct);
        return count==0?Results.NotFound():Results.NoContent();
    }
    private static async Task<IResult> Credential(Guid tenant,Guid channel,Guid source,StreamingDbContext db,TenantAccess access,ClaimsPrincipal user,HttpContext http,CancellationToken ct)
    {
        http.Response.Headers.CacheControl="private, no-store";
        if(await Channel(tenant,channel,db,access,user,ct) is null)return Results.NotFound();
        var row=await Active(db,tenant,channel,source).AsNoTracking().Select(x=>new {x.Id,x.CreatedUtc,x.ExpiresUtc,x.RowVersion}).SingleOrDefaultAsync(ct);
        return row is null?Results.NotFound():Results.Ok(row);
    }
    // Internal engine contract; no public verification oracle. Source and channel must still be enabled.
    internal static async Task<bool> VerifyAsync(StreamingDbContext db,Guid tenant,Guid channel,Guid source,string? key,DateTimeOffset now,CancellationToken ct)
    {
        if(key is null || key.Length!=64)return false;
        byte[] secret;
        try{secret=Convert.FromHexString(key);}catch(FormatException){return false;}
        try
        {
            var digest=await Active(db,tenant,channel,source).AsNoTracking().Where(x=>x.ExpiresUtc>now &&
                db.LiveChannelRows.Any(c=>c.TenantId==tenant && c.Id==channel && c.Enabled) &&
                db.LiveSourceRows.Any(s=>s.ChannelId==channel && s.Id==source && s.Enabled && (s.Protocol=="RTMP" || s.Protocol=="SRT")))
                .Select(x=>x.Digest).SingleOrDefaultAsync(ct);
            return digest is not null && CryptographicOperations.FixedTimeEquals(digest,SHA256.HashData(secret));
        }
        finally{CryptographicOperations.ZeroMemory(secret);}
    }
}
