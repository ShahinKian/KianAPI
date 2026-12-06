#nullable enable
using System.Security.Claims;
using System.Text;
using Kian.InternetRadio.Api.Tenancy;
using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Api.Platform;

// Opt-in diagnostic delivery of immutable snapshots. Not a continuous live origin.
internal static class LiveRenditionDelivery
{
    internal static void Map(RouteGroupBuilder group)=>
        group.MapGet("/channels/{channel:guid}/audience/sessions/{session:guid}/renditions/{generation:guid}/{resource}",Read);

    private static async Task<IResult> Read(Guid tenant,Guid channel,Guid session,Guid generation,string resource,
        StreamingDbContext db,TenantAccess access,ClaimsPrincipal user,HttpContext http,IConfiguration config,CancellationToken ct)
    {
        http.Response.Headers.CacheControl="private, no-store";
        if(!config.GetValue<bool>("LiveStreaming:Transcoding:SnapshotDeliveryEnabled"))return Results.NotFound();
        if(!LiveRenditionSnapshot.ValidResource(resource) || http.Request.Query.Count!=0 || http.Request.Headers.ContainsKey("Range"))
            return Results.BadRequest();
        var budget=http.RequestServices.GetService<LiveHlsBudget>();
        if(budget is null || !budget.TryEnter())return Results.StatusCode(429);
        try
        {
            var result=await Fetch(tenant,channel,session,generation,resource,db,access,user,http,config,ct);
            return new BudgetedResult(result,budget);
        }
        catch{budget.Exit();throw;}
    }

    private sealed class BudgetedResult(IResult inner,LiveHlsBudget budget):IResult
    {
        public async Task ExecuteAsync(HttpContext context)
        {
            try{await inner.ExecuteAsync(context);}
            finally{budget.Exit();}
        }
    }

    private static async Task<bool> Eligible(StreamingDbContext db,Guid tenant,Guid channel,Guid publisher,Guid generation,CancellationToken ct)
    {
        var now=DateTimeOffset.UtcNow;
        return await db.LiveTranscodingLeases.AsNoTracking().AnyAsync(x=>x.Id==generation && x.TenantId==tenant &&
            x.ChannelId==channel && x.PublisherLeaseId==publisher && x.EndReason=="Completed" &&
            x.EndedUtc!=null && x.EndedUtc>=now.AddSeconds(-20) && x.EndedUtc<=now,ct);
    }

    private static async Task<IResult> Fetch(Guid tenant,Guid channel,Guid session,Guid generation,string resource,
        StreamingDbContext db,TenantAccess access,ClaimsPrincipal user,HttpContext http,IConfiguration config,CancellationToken ct)
    {
        var grant=await LiveAudienceEndpoints.AuthorizeAsync(tenant,channel,session,db,access,user,http,ct);
        if(grant is null || !await Eligible(db,tenant,channel,grant.PublisherId,generation,ct))return Results.NotFound();
        var directory=LiveRenditionSnapshot.DirectoryFor(config["LiveStreaming:Transcoding:SnapshotRoot"],tenant,channel,grant.PublisherId,generation);
        if(directory is null)return Results.StatusCode(503);
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(3));
        try
        {
            var bytes=await LiveRenditionSnapshot.ReadAsync(directory,resource,timeout.Token);
            if(bytes is null)return Results.NotFound();
            var final=await LiveAudienceEndpoints.AuthorizeAsync(tenant,channel,session,db,access,user,http,ct);
            if(final is null || final.PublisherId!=grant.PublisherId ||
                !await Eligible(db,tenant,channel,grant.PublisherId,generation,ct))return Results.NotFound();
            if(resource.EndsWith(".m3u8",StringComparison.Ordinal))
            {
                var text=LiveHlsEndpoints.Rewrite(new UTF8Encoding(false,true).GetString(bytes));
                return text is null?Results.StatusCode(502):Results.Text(text,"application/vnd.apple.mpegurl");
            }
            return Results.Bytes(bytes,"video/mp2t");
        }
        catch(Exception ex) when(!ct.IsCancellationRequested && ex is IOException or UnauthorizedAccessException or DecoderFallbackException or OperationCanceledException)
        {return Results.StatusCode(503);}
    }
}
