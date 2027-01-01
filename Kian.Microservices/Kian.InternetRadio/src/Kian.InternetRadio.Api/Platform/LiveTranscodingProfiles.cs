#nullable enable
using System.Security.Claims;
using Kian.InternetRadio.Api.Tenancy;
using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Api.Platform;

// Planning only: never starts an encoder or claims that a rendition is playable.
internal static class LiveTranscodingProfiles
{
    internal sealed record Profile(string Id,int? Width,int? Height,int? FramesPerSecond,int VideoKbps,int AudioKbps)
    {
        public int Bandwidth=>checked((VideoKbps+AudioKbps)*1250);
    }

    internal static IReadOnlyList<Profile> Select(string kind,int? width,int? height,int maximumHeight,int maximumRenditions)
    {
        if(maximumHeight is <144 or >1080 || maximumRenditions is <1 or >4)
            throw new ArgumentOutOfRangeException(nameof(maximumRenditions));
        if(string.Equals(kind, "Audio", StringComparison.Ordinal))
        {
            if(width is not null)throw new ArgumentException("Audio has no video dimensions.", nameof(width));
            if(height is not null)throw new ArgumentException("Audio has no video dimensions.", nameof(height));
            return new[]{new Profile("a64",null,null,null,0,64),new Profile("a128",null,null,null,0,128),
                new Profile("a192",null,null,null,0,192)}.Take(maximumRenditions).ToArray();
        }
        if(!string.Equals(kind, "Video", StringComparison.Ordinal))throw new ArgumentException("Invalid source dimensions or media kind.", nameof(kind));
        if(width is null or <2 or >7680)throw new ArgumentException("Invalid source dimensions or media kind.", nameof(width));
        if(height is null or <2 or >4320)throw new ArgumentException("Invalid source dimensions or media kind.", nameof(height));
        // Fit into a bounded box, preserving aspect ratio and never upscaling either dimension.
        var ceiling=Math.Min(height.Value,maximumHeight);
        var ladder=new[]{(Height:360,Rate:600),(Height:480,Rate:1000),(Height:720,Rate:2200),(Height:1080,Rate:4000)};
        var candidates=ladder.Where(x=>x.Height<=ceiling).ToList();
        if(candidates.Count==0)candidates.Add((ceiling/2*2,400));
        return candidates.Select(x=>{
            var scale=Math.Min(1d,Math.Min((double)x.Height/height.Value,1920d/width.Value));
            var w=(int)(width.Value*scale)/2*2;
            var h=(int)(height.Value*scale)/2*2;
            return new Profile($"v{h}",w,h,30,x.Rate,128);
        }).Where(x=>x.Width>=2 && x.Height>=2).DistinctBy(x=>x.Id).Take(maximumRenditions).ToArray();
    }

    internal static void Map(RouteGroupBuilder group)=>
        group.MapGet("/channels/{channel:guid}/transcoding/profiles",Read);

    private static async Task<IResult> Read(Guid tenant,Guid channel,StreamingDbContext db,TenantAccess access,
        ClaimsPrincipal user,HttpContext http,IConfiguration config,CancellationToken ct,int? width=null,int? height=null)
    {
        http.Response.Headers.CacheControl="private, no-store";
        var row=await db.LiveChannelRows.AsNoTracking().SingleOrDefaultAsync(x=>x.TenantId==tenant && x.Id==channel,ct);
        if(row is null || !await access.Centers(user,tenant,true).AnyAsync(x=>x.PublicId==row.CenterId,ct))return Results.NotFound();
        try
        {
            var profiles=Select(row.MediaKind,width,height,Math.Clamp(config.GetValue("LiveStreaming:Transcoding:MaxHeight",720),144,1080),
                Math.Clamp(config.GetValue("LiveStreaming:Transcoding:MaxRenditions",3),1,4));
            if(profiles.Count==0)return Results.BadRequest("Source dimensions cannot produce a valid rendition.");
            return Results.Ok(new {channel,mediaKind=row.MediaKind,profiles,executionAvailable=false});
        }
        catch(ArgumentException){return Results.BadRequest("Invalid source dimensions.");}
    }
}
