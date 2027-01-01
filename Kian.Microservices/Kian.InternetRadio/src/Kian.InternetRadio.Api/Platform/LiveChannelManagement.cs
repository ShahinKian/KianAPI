#nullable enable
using System.Security.Claims;
using Kian.InternetRadio.Api.Tenancy;
using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Api.Platform;

// Channel configuration only; no ingest credentials or public playback URLs.
internal static class LiveChannelManagement
{
    internal static void Map(RouteGroupBuilder group)
    {
        group.MapGet("/centers/{center:guid}/channels/manage",List);
        group.MapGet("/channels/{channel:guid}/manage",Read);
        group.MapPut("/channels/{channel:guid}/manage",Update);
    }
    public sealed record ChannelRequest(string Title,string Description,string MediaKind,string TimeZoneId,string PosterKey,
        bool Enabled,bool AllowAds,int DvrSeconds,bool RecordingEnabled,bool CatchupEnabled,int? MaxConcurrentViewers,byte[]? RowVersion,bool ClassroomOnly=false);
    internal static bool Valid(ChannelRequest x)
    {
        if(string.IsNullOrWhiteSpace(x.Title) || x.Title.Length>200 || x.Description is null || x.Description.Length>2000 ||
            x.MediaKind is not ("Audio" or "Video") || x.DvrSeconds is <0 or >604800 || x.MaxConcurrentViewers is <=0 or >1000000 ||
            string.IsNullOrWhiteSpace(x.TimeZoneId) || x.TimeZoneId.Length>100 || x.PosterKey is null || x.PosterKey.Length>500 ||
            (x.CatchupEnabled && !x.RecordingEnabled) || (x.ClassroomOnly && (x.AllowAds || x.RecordingEnabled || x.CatchupEnabled)))return false;
        try{_ = TimeZoneInfo.FindSystemTimeZoneById(x.TimeZoneId);return true;}
        catch(TimeZoneNotFoundException){return false;}
        catch(InvalidTimeZoneException){return false;}
    }
    internal static void Apply(LiveChannel row,ChannelRequest x)
    {
        row.Title=x.Title.Trim();row.Description=x.Description;row.MediaKind=x.MediaKind;row.TimeZoneId=x.TimeZoneId;
        row.PosterKey=x.PosterKey;row.Enabled=x.Enabled;row.AllowAds=x.AllowAds;row.DvrSeconds=x.DvrSeconds;
        row.RecordingEnabled=x.RecordingEnabled;row.CatchupEnabled=x.CatchupEnabled;row.MaxConcurrentViewers=x.MaxConcurrentViewers;
    }
    private static async Task<IResult> List(Guid tenant,Guid center,StreamingDbContext db,TenantAccess access,ClaimsPrincipal user,
        HttpContext http,CancellationToken ct,int page=1,int size=25)
    {
        http.Response.Headers.CacheControl="private, no-store";
        if(!await access.Centers(user,tenant,true).AnyAsync(x=>x.PublicId==center,ct))return Results.NotFound();
        if(page is <1 or >1000 || size is <1 or >100)return Results.BadRequest();
        var rows=await db.LiveChannelRows.AsNoTracking().Where(x=>x.TenantId==tenant && x.CenterId==center)
            .OrderBy(x=>x.Title).ThenBy(x=>x.Id).Skip((page-1)*size).Take(size+1).ToListAsync(ct);
        return Results.Ok(new {page,size,hasMore=rows.Count>size,items=rows.Take(size)});
    }
    private static async Task<IResult> Read(Guid tenant,Guid channel,StreamingDbContext db,TenantAccess access,ClaimsPrincipal user,
        HttpContext http,CancellationToken ct)
    {
        http.Response.Headers.CacheControl="private, no-store";
        var row=await db.LiveChannelRows.AsNoTracking().SingleOrDefaultAsync(x=>x.TenantId==tenant && x.Id==channel,ct);
        if(row is null || !await access.Centers(user,tenant,true).AnyAsync(x=>x.PublicId==row.CenterId,ct))return Results.NotFound();
        return Results.Ok(row);
    }
    private static async Task<IResult> Update(Guid tenant,Guid channel,ChannelRequest input,StreamingDbContext db,TenantAccess access,
        ClaimsPrincipal user,HttpContext http,CancellationToken ct)
    {
        http.Response.Headers.CacheControl="private, no-store";
        var row=await db.LiveChannelRows.SingleOrDefaultAsync(x=>x.TenantId==tenant && x.Id==channel,ct);
        if(row is null || !await access.Centers(user,tenant,true).AnyAsync(x=>x.PublicId==row.CenterId,ct))return Results.NotFound();
        if(!Valid(input) || input.RowVersion is null || input.RowVersion.Length!=8)return Results.BadRequest();
        if(!row.RowVersion.SequenceEqual(input.RowVersion))return Results.Conflict("Channel configuration changed.");
        // Media kind is immutable; future ingest/output provisioning depends on it.
        if(input.ClassroomOnly!=row.ClassroomOnly)return Results.Conflict("Channel audience policy is immutable.");
        if(!string.Equals(input.MediaKind, row.MediaKind, StringComparison.Ordinal))return Results.Conflict("Channel media kind is immutable.");
        if(!string.Equals(row.Status, "Offline", StringComparison.Ordinal))return Results.Conflict("Stop channel before changing configuration.");
        Apply(row,input);
        try{await db.SaveChangesAsync(ct);}catch(DbUpdateConcurrencyException){return Results.Conflict();}
        return Results.Ok(new {row.Id,row.RowVersion});
    }
}
