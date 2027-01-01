#nullable enable
using System.Security.Claims;
using System.Text;
using Kian.InternetRadio.Api.Tenancy;
using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Api.Platform;

// Restricted owner preview, not subscriber delivery. No public recording URLs.
internal static class LiveRecordingPlayback
{
    internal static void Map(RouteGroupBuilder group)=>
        group.MapGet("/channels/{channel:guid}/recordings/{recording:guid}/preview/{resource}",Read);

    internal static IQueryable<LiveRecording> Eligible(StreamingDbContext db,Guid tenant,Guid channel,Guid recording,DateTimeOffset now)=>
        db.LiveRecordingRows.AsNoTracking().Where(x=>x.TenantId==tenant && x.ChannelId==channel && x.Id==recording &&
            x.Status=="Archived" && x.RetainUntilUtc>now && x.GenerationId!=null && x.PublisherLeaseId!=null);

    private static async Task<IResult> Read(Guid tenant,Guid channel,Guid recording,string resource,StreamingDbContext db,
        TenantAccess access,ClaimsPrincipal user,HttpContext http,IConfiguration config,CancellationToken ct)
    {
        http.Response.Headers.CacheControl="private, no-store";
        if(!config.GetValue<bool>("LiveStreaming:Recording:OwnerPreviewEnabled"))return Results.NotFound();
        if(!LiveRenditionSnapshot.ValidResource(resource) || http.Request.Query.Count!=0 || http.Request.Headers.ContainsKey("Range"))return Results.BadRequest();
        if(await LiveRecordingEndpoints.Allowed(tenant,channel,db,access,user,ct) is not {Enabled:true,RecordingEnabled:true})return Results.NotFound();
        var budget=http.RequestServices.GetRequiredService<LiveHlsBudget>();
        if(!budget.TryEnter())return Results.StatusCode(429);
        try
        {
            var row=await Eligible(db,tenant,channel,recording,DateTimeOffset.UtcNow).SingleOrDefaultAsync(ct);
            if(row is null)return new PreviewResult(Results.NotFound(),budget);
            var path=LiveRenditionSnapshot.DirectoryFor(config["LiveStreaming:Recording:Root"],tenant,channel,row.PublisherLeaseId!.Value,row.GenerationId!.Value);
            if(path is null)return new PreviewResult(Results.StatusCode(503),budget);
            using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(3));
            var bytes=await LiveRenditionSnapshot.ReadAsync(path,resource,timeout.Token);
            if(bytes is null || await LiveRecordingEndpoints.Allowed(tenant,channel,db,access,user,ct) is not {Enabled:true,RecordingEnabled:true} ||
                !await Eligible(db,tenant,channel,recording,DateTimeOffset.UtcNow).AnyAsync(ct))
                return new PreviewResult(Results.NotFound(),budget);
            if(resource.EndsWith(".m3u8",StringComparison.Ordinal))
            {
                var text=LiveHlsEndpoints.Rewrite(new UTF8Encoding(false,true).GetString(bytes));
                return new PreviewResult(text is null?Results.StatusCode(502):Results.Text(text,"application/vnd.apple.mpegurl"),budget);
            }
            return new PreviewResult(Results.Bytes(bytes,"video/mp2t"),budget);
        }
        catch(Exception ex) when(!ct.IsCancellationRequested && ex is IOException or UnauthorizedAccessException or DecoderFallbackException or OperationCanceledException)
        {return new PreviewResult(Results.StatusCode(503),budget);}
        catch{budget.Exit();throw;}
    }

    private sealed class PreviewResult(IResult inner,LiveHlsBudget budget):IResult
    {
        public async Task ExecuteAsync(HttpContext httpContext)
        {try{await inner.ExecuteAsync(httpContext);}finally{budget.Exit();}}
    }
}
