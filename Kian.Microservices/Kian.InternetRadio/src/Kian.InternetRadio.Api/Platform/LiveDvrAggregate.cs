#nullable enable
using System.Security.Claims;
using System.Text;
using Kian.InternetRadio.Api.Tenancy;
using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Api.Platform;

internal static class LiveDvrAggregate
{
    internal static void Map(RouteGroupBuilder group)
    {
        var g=group.MapGroup("/channels/{channel:guid}/audience/dvr");
        g.MapPost("/manifest",Manifest);
        g.MapGet("/{recording:guid}/{resource}",Segment);
    }
    public sealed record ManifestRequest(Guid[]? RecordingIds);
    private static async Task<IResult> Manifest(Guid tenant,Guid channel,ManifestRequest input,StreamingDbContext db,TenantAccess access,
        ClaimsPrincipal user,HttpContext http,IConfiguration config,CancellationToken ct)
    {
        http.Response.Headers.CacheControl="private, no-store";
        if(!config.GetValue<bool>("LiveStreaming:Recording:AggregateReplayEnabled"))return Results.NotFound();
        if(input.RecordingIds is not {Length:>=1 and <=DvrAggregateManifest.MaxRecordings} ids ||
            ids.Any(x=>x==Guid.Empty) || ids.Distinct().Count()!=ids.Length)return Results.BadRequest();
        var policy=await LiveAudienceReplay.Allowed(tenant,channel,db,access,user,http,config,ct);
        if(policy is null || policy.MediaKind is not ("Audio" or "Video"))return Results.NotFound();
        var budget=http.RequestServices.GetRequiredService<LiveHlsBudget>();
        if(!budget.TryEnter())return Results.StatusCode(429);
        try
        {
            var now=DateTimeOffset.UtcNow;
            var rows=await LiveAudienceReplay.Eligible(db,tenant,channel,policy.DvrSeconds,now,LiveAudienceReplay.Approved(config))
                .Where(x=>ids.Contains(x.Id)).OrderBy(x=>x.StartedUtc).ThenBy(x=>x.Id).ToListAsync(ct);
            if(rows.Count!=ids.Length)return Results.NotFound();
            // Reject overlapping observed capture intervals; never duplicate a recording range.
            for(var i=1;i<rows.Count;i++)if(rows[i-1].EndedUtc>rows[i].StartedUtc)return Results.Conflict();
            using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(5));
            var (recordings,readError)=await ReadRecordingsAsync(rows,tenant,channel,policy.MediaKind,config,timeout.Token);
            if(readError is not null)return readError;
            var final=await LiveAudienceReplay.Allowed(tenant,channel,db,access,user,http,config,ct);
            if(final is null || !string.Equals(final.MediaKind, policy.MediaKind, StringComparison.Ordinal) || !config.GetValue<bool>("LiveStreaming:Recording:AggregateReplayEnabled"))return Results.NotFound();
            var current=await LiveAudienceReplay.Eligible(db,tenant,channel,final.DvrSeconds,DateTimeOffset.UtcNow,LiveAudienceReplay.Approved(config))
                .Where(x=>ids.Contains(x.Id)).Select(x=>new{x.Id,x.GenerationId,x.PublisherLeaseId}).ToListAsync(ct);
            if(current.Count!=rows.Count || rows.Any(r=>!current.Any(x=>x.Id==r.Id && x.GenerationId==r.GenerationId && x.PublisherLeaseId==r.PublisherLeaseId)))return Results.NotFound();
            var manifest=DvrAggregateManifest.Build(recordings!);
            if(manifest is null)return Results.StatusCode(502);
            return Results.Ok(new{manifest,recordingIds=recordings!.Select(x=>x.Id),durationSeconds=recordings!.SelectMany(x=>x.Segments).Sum(x=>x.Duration),
                continuous=false,frameAccurate=false,programmeComplete=false,mediaKind=policy.MediaKind});
        }
        catch(Exception ex) when(!ct.IsCancellationRequested && ex is IOException or UnauthorizedAccessException or DecoderFallbackException or OperationCanceledException)
        {return Results.StatusCode(503);}
        finally{budget.Exit();}
    }
    private static async Task<(List<DvrAggregateManifest.Recording>? Recordings,IResult? Error)> ReadRecordingsAsync(IReadOnlyList<LiveRecording> rows,Guid tenant,Guid channel,string mediaKind,IConfiguration config,CancellationToken ct)
    {
        var recordings=new List<DvrAggregateManifest.Recording>();
        var prefix=string.Equals(mediaKind, "Audio", StringComparison.Ordinal)?"a0":"v0";
        foreach(var row in rows)
        {
            var path=LiveRenditionSnapshot.DirectoryFor(config["LiveStreaming:Recording:Root"],tenant,channel,row.PublisherLeaseId!.Value,row.GenerationId!.Value);
            if(path is null)return (null,Results.StatusCode(503));
            var bytes=await LiveRenditionSnapshot.ReadAsync(path,prefix+"_index.m3u8",ct);
            var segments=bytes is null?null:DvrAggregateManifest.Parse(new UTF8Encoding(false,true).GetString(bytes),mediaKind);
            if(segments is null)return (null,Results.StatusCode(502));
            recordings.Add(new(row.Id,row.StartedUtc,segments));
        }
        return (recordings,null);
    }

    private static Task<IResult> Segment(Guid tenant,Guid channel,Guid recording,string resource,StreamingDbContext db,TenantAccess access,
        ClaimsPrincipal user,HttpContext http,IConfiguration config,CancellationToken ct)
    {
        http.Response.Headers.CacheControl="private, no-store";
        if(!config.GetValue<bool>("LiveStreaming:Recording:AggregateReplayEnabled") ||
            !System.Text.RegularExpressions.Regex.IsMatch(resource,@"\A[av]0_seg[0-9]{6}\.ts\z",System.Text.RegularExpressions.RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1)))
            return Task.FromResult<IResult>(Results.NotFound());
        return LiveAudienceReplay.Read(tenant,channel,recording,resource,db,access,user,http,config,ct);
    }
}
