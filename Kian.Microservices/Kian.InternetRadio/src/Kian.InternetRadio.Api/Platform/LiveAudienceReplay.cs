#nullable enable
using System.Security.Claims;
using System.Text;
using Kian.InternetRadio.Api.Tenancy;
using Kian.InternetRadio.Api.Platform.Infrastructure;
using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Api.Platform;

// Explicit recording-level operator approval. No continuous DVR or programme-completeness claim.
internal static class LiveAudienceReplay
{
    internal static void Map(RouteGroupBuilder group)
    {
        group.MapGet("/channels/{channel:guid}/audience/recordings",List);
        group.MapGet("/channels/{channel:guid}/audience/recordings/{recording:guid}/hls/{resource}",Read);
    }
    internal static async Task<LiveChannel?> Allowed(Guid tenant,Guid channel,StreamingDbContext db,TenantAccess access,ClaimsPrincipal user,HttpContext http,IConfiguration config,CancellationToken ct)
    {
        if(!config.GetValue<bool>("LiveStreaming:Recording:AudienceReplayEnabled") || AudienceEntitlement.Actor(user)<=0 ||
            HlsSessionEncryption.Enabled(config))return null;
        var row=await db.LiveChannelRows.AsNoTracking().SingleOrDefaultAsync(x=>x.TenantId==tenant && x.Id==channel,ct);
        if(row is null || !AudienceReplayPolicy.Eligible(row.Enabled,row.RecordingEnabled,row.CatchupEnabled,row.ClassroomOnly,row.DvrSeconds) ||
            !await access.Centers(user,tenant).AnyAsync(x=>x.PublicId==row.CenterId,ct))return null;
        var library=http.RequestServices.GetService<LibraryDbContext>();
        var assets=http.RequestServices.GetService<MediaAssetDbContext>();
        if(library is null || assets is null || await DrmProtection.IsRequiredAsync(library,tenant,ct) ||
            await library.PlaybackWatermarkPolicies.AnyAsync(x=>x.TenantId==tenant && x.Enabled,ct) ||
            await assets.WatermarkPolicies.AnyAsync(x=>x.TenantId==tenant && x.Enabled,ct) ||
            await assets.StorageRegions.AnyAsync(x=>x.TenantId==tenant,ct))return null;
        return row;
    }
    internal static Guid[] Approved(IConfiguration config)=>
        (config.GetSection("LiveStreaming:Recording:AudienceApprovedRecordingIds").Get<Guid[]>()??[]).Where(x=>x!=Guid.Empty).Distinct().Take(1000).ToArray();
    internal static IQueryable<LiveRecording> Eligible(StreamingDbContext db,Guid tenant,Guid channel,int seconds,DateTimeOffset now,Guid[] approved)=>
        db.LiveRecordingRows.AsNoTracking().Where(x=>x.TenantId==tenant && x.ChannelId==channel && (x.ReplayRevision==0 && approved.Contains(x.Id) || x.ReplayApproved && x.ReplayUntilUtc>now) &&
            x.Status=="Archived" && x.RetainUntilUtc>now && x.GenerationId!=null && x.PublisherLeaseId!=null &&
            x.StartedUtc>=now.AddSeconds(-seconds) && x.EndedUtc>x.StartedUtc && x.EndedUtc<=now);
    private static async Task<IResult> List(Guid tenant,Guid channel,StreamingDbContext db,TenantAccess access,ClaimsPrincipal user,HttpContext http,IConfiguration config,CancellationToken ct)
    {
        http.Response.Headers.CacheControl="private, no-store";
        var policy=await Allowed(tenant,channel,db,access,user,http,config,ct);
        if(policy is null)return Results.NotFound();
        var now=DateTimeOffset.UtcNow;
        var rows=await Eligible(db,tenant,channel,policy.DvrSeconds,now,Approved(config)).OrderByDescending(x=>x.StartedUtc).ThenBy(x=>x.Id).Take(100)
            .Select(x=>new{x.Id,x.StartedUtc,x.EndedUtc,x.RetainUntilUtc,x.ReplayUntilUtc,x.ReplayRevision}).ToListAsync(ct);
        var items=rows.Select(x=>new{x.Id,x.StartedUtc,x.EndedUtc,RetainUntilUtc=x.ReplayRevision>0 && x.ReplayUntilUtc<x.RetainUntilUtc?x.ReplayUntilUtc:x.RetainUntilUtc});
        return Results.Ok(new{items,continuous=false,programmeComplete=false,mediaKind=policy.MediaKind});
    }
    internal static async Task<IResult> Read(Guid tenant,Guid channel,Guid recording,string resource,StreamingDbContext db,TenantAccess access,ClaimsPrincipal user,HttpContext http,IConfiguration config,CancellationToken ct)
    {
        http.Response.Headers.CacheControl="private, no-store";
        http.Response.Headers["X-Content-Type-Options"]="nosniff";
        if(http.Request.Query.Count!=0 || http.Request.Headers.ContainsKey("Range") || !LiveRenditionSnapshot.ValidResource(resource))return Results.BadRequest();
        var policy=await Allowed(tenant,channel,db,access,user,http,config,ct);
        if(policy is null || !AudienceReplayPolicy.Resource(resource,policy.MediaKind))return Results.NotFound();
        var budget=http.RequestServices.GetRequiredService<LiveHlsBudget>();
        if(!budget.TryEnter())return Results.StatusCode(429);
        try
        {
            var row=await Eligible(db,tenant,channel,policy.DvrSeconds,DateTimeOffset.UtcNow,Approved(config)).SingleOrDefaultAsync(x=>x.Id==recording,ct);
            if(row is null)return new BudgetResult(Results.NotFound(),budget);
            var path=LiveRenditionSnapshot.DirectoryFor(config["LiveStreaming:Recording:Root"],tenant,channel,row.PublisherLeaseId!.Value,row.GenerationId!.Value);
            if(path is null)return new BudgetResult(Results.StatusCode(503),budget);
            using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(3));
            var bytes=await LiveRenditionSnapshot.ReadAsync(path,resource,timeout.Token);
            var final=await Allowed(tenant,channel,db,access,user,http,config,ct);
            if(bytes is null || final is null || !string.Equals(final.MediaKind, policy.MediaKind, StringComparison.Ordinal) ||
                !await Eligible(db,tenant,channel,final.DvrSeconds,DateTimeOffset.UtcNow,Approved(config)).AnyAsync(x=>x.Id==recording && x.GenerationId==row.GenerationId && x.PublisherLeaseId==row.PublisherLeaseId,ct))
                return new BudgetResult(Results.NotFound(),budget);
            if(resource.EndsWith(".m3u8",StringComparison.Ordinal))
            {
                var text=LiveHlsEndpoints.Rewrite(new UTF8Encoding(false,true).GetString(bytes));
                if(text is null || (!string.Equals(resource, "master.m3u8", StringComparison.Ordinal) && !text.Contains("#EXT-X-ENDLIST",StringComparison.Ordinal)))
                    return new BudgetResult(Results.StatusCode(502),budget);
                return new BudgetResult(Results.Text(text,"application/vnd.apple.mpegurl"),budget);
            }
            return new BudgetResult(Results.Bytes(bytes,"video/mp2t"),budget);
        }
        catch(Exception ex) when(!ct.IsCancellationRequested && ex is IOException or UnauthorizedAccessException or DecoderFallbackException or OperationCanceledException)
        {return new BudgetResult(Results.StatusCode(503),budget);}
        catch{budget.Exit();throw;}
    }
    private sealed class BudgetResult(IResult inner,LiveHlsBudget budget):IResult
    {
        public async Task ExecuteAsync(HttpContext httpContext)
        {try{await inner.ExecuteAsync(httpContext);}finally{budget.Exit();}}
    }
}
