#nullable enable
using System.Security.Claims;
using Kian.InternetRadio.Api.Tenancy;
using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Api.Platform;
public static class OnDemandDiscoveryEndpoints
{
    public static void Map(RouteGroupBuilder group)
    {
        var g=group.MapGroup("/centers/{center:guid}/on-demand/discovery");
        g.MapGet("/home",Home);
        g.MapGet("/categories",Categories);
        g.MapGet("/categories/{category:guid}/contents",CategoryContents);
        g.MapPut("/featured",SaveFeatured);
    }
    private static Task<bool> Allowed(TenantAccess access,ClaimsPrincipal user,Guid tenant,Guid center,CancellationToken ct,bool owner=false)=>
        access.Centers(user,tenant,owner).AnyAsync(x=>x.PublicId==center,ct);
    public sealed record Card(Guid Id,string Title,string Kind,string Structure,string MediaKind,string Language,long? DurationMilliseconds,string? TranslationCulture);
    private static IQueryable<Card> Cards(IQueryable<LocalizedContent.View> query)=>query.Select(x=>
        new Card(x.Id,x.Title,x.Kind,x.Structure,x.MediaKind,x.Language,x.DurationMilliseconds,x.TranslationCulture));
    private static async Task<IResult> Home(Guid tenant,Guid center,LibraryDbContext db,TenantAccess access,
        ClaimsPrincipal user,HttpContext http,CancellationToken ct,int limit=12)
    {
        if(!await Allowed(access,user,tenant,center,ct)) return Results.NotFound();
        if(limit is <1 or >30) return Results.BadRequest();
        var actor=AudienceEntitlement.Actor(user);if(actor<=0)return Results.NotFound();
        var now=DateTimeOffset.UtcNow;
        var available=LocalizedContent.Project(db,OnDemandCatalogEndpoints.Available(db,tenant,center,now,PlaybackAccess.Region(http,http.RequestServices.GetRequiredService<IConfiguration>())),http);
        var recent=await Cards(from c in available join p in db.Publications.AsNoTracking()
            on c.Id equals p.ContentId where p.TenantId==tenant && p.CenterId==center &&
            p.Enabled && p.StartUtc<=now && (p.EndUtc==null || p.EndUtc>now)
            orderby p.StartUtc descending,c.Id select c).Take(limit).ToListAsync(ct);
        var featured=await Cards(from s in db.DiscoverySelections.AsNoTracking()
            join c in available on s.ContentId equals c.Id
            where s.TenantId==tenant && s.CenterId==center orderby s.Position select c).Take(limit).ToListAsync(ct);
        var cutoff=now.AddDays(-7);
        var popularity=db.PlaybackSessions.AsNoTracking().Where(x=>x.TenantId==tenant && x.CenterId==center &&
            x.LastSeenUtc>=cutoff && x.LastSeenUtc<=now && x.CreditedPlaybackSeconds>=30)
            .Select(x=>new {x.ContentId,x.UserId}).Distinct().GroupBy(x=>x.ContentId)
            .Select(g=>new {ContentId=g.Key,Listeners=g.Count()});
        var popular=await Cards(from c in available join p in popularity on c.Id equals p.ContentId
            where p.Listeners>=3 orderby p.Listeners descending,c.Id select c).Take(limit).ToListAsync(ct);
        var audio=await Cards(available.Where(x=>x.MediaKind=="Audio").OrderByDescending(x=>x.CreatedUtc).ThenBy(x=>x.Id)).Take(limit).ToListAsync(ct);
        var video=await Cards(available.Where(x=>x.MediaKind=="Video").OrderByDescending(x=>x.CreatedUtc).ThenBy(x=>x.Id)).Take(limit).ToListAsync(ct);
        http.Response.Headers.CacheControl="private, no-store";
        var statuses=await AudienceEntitlement.ReadAsync(db,tenant,actor,featured.Concat(recent).Concat(popular).Concat(audio).Concat(video).Select(x=>x.Id),now,ct);
        object Describe(Card x)=>new {x.Id,x.Title,x.Kind,x.Structure,x.MediaKind,x.Language,x.DurationMilliseconds,x.TranslationCulture,access=statuses.GetValueOrDefault(x.Id)};
        return Results.Ok(new {featured=featured.Select(Describe),recent=recent.Select(Describe),popular=popular.Select(Describe),audio=audio.Select(Describe),video=video.Select(Describe)});
    }
    private static async Task<IResult> Categories(Guid tenant,Guid center,LibraryDbContext db,TenantAccess access,
        ClaimsPrincipal user,HttpContext http,CancellationToken ct,int page=1,int size=50)
    {
        if(!await Allowed(access,user,tenant,center,ct)) return Results.NotFound();
        if(page is <1 or >1000 || size is <1 or >100) return Results.BadRequest();
        var available=OnDemandCatalogEndpoints.Available(db,tenant,center,DateTimeOffset.UtcNow,PlaybackAccess.Region(http,http.RequestServices.GetRequiredService<IConfiguration>()));
        var rows=await LocalizedContent.Categories(db,db.Categories.AsNoTracking().Where(c=>c.TenantId==tenant &&
            db.CategoryLinks.Any(l=>l.TenantId==tenant && l.CategoryId==c.Id && available.Any(a=>a.Id==l.ContentId))),http)
            .OrderBy(x=>x.Name).ThenBy(x=>x.Id).Skip((page-1)*size).Take(size+1)
            .Select(x=>new {x.Id,x.Name,x.Slug,x.TranslationCulture}).ToListAsync(ct);
        http.Response.Headers.CacheControl="private, no-store";
        return Results.Ok(new {page,size,hasMore=rows.Count>size,items=rows.Take(size)});
    }
    private static async Task<IResult> CategoryContents(Guid tenant,Guid center,Guid category,LibraryDbContext db,TenantAccess access,
        ClaimsPrincipal user,HttpContext http,CancellationToken ct,int page=1,int size=24)
    {
        if(!await Allowed(access,user,tenant,center,ct)) return Results.NotFound();
        if(page is <1 or >1000 || size is <1 or >100) return Results.BadRequest();
        var actor=AudienceEntitlement.Actor(user);if(actor<=0)return Results.NotFound();
        var now=DateTimeOffset.UtcNow;
        var available=OnDemandCatalogEndpoints.Available(db,tenant,center,now,PlaybackAccess.Region(http,http.RequestServices.GetRequiredService<IConfiguration>()));
        var query=LocalizedContent.Project(db,available.Where(c=>db.CategoryLinks.Any(l=>l.TenantId==tenant && l.CategoryId==category && l.ContentId==c.Id)),http);
        var rows=await Cards(query.OrderByDescending(x=>x.CreatedUtc).ThenBy(x=>x.Id)).Skip((page-1)*size).Take(size+1).ToListAsync(ct);
        http.Response.Headers.CacheControl="private, no-store";
        var visible=rows.Take(size).ToArray();
        var statuses=await AudienceEntitlement.ReadAsync(db,tenant,actor,visible.Select(x=>x.Id),now,ct);
        return Results.Ok(new {page,size,hasMore=rows.Count>size,items=visible.Select(x=>new {x.Id,x.Title,x.Kind,x.Structure,x.MediaKind,x.Language,x.DurationMilliseconds,x.TranslationCulture,access=statuses.GetValueOrDefault(x.Id)})});
    }
    public sealed record FeaturedRequest(Guid[] ContentIds);
    private static async Task<IResult> SaveFeatured(Guid tenant,Guid center,FeaturedRequest input,LibraryDbContext db,
        TenantAccess access,ClaimsPrincipal user,HttpContext http,CancellationToken ct)
    {
        if(!await Allowed(access,user,tenant,center,ct,true)) return Results.NotFound();
        if(input.ContentIds is null || input.ContentIds.Length>50 || input.ContentIds.Any(x=>x==Guid.Empty) ||
            input.ContentIds.Distinct().Count()!=input.ContentIds.Length) return Results.BadRequest();
        await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
        var ids=input.ContentIds;
        if(await OnDemandCatalogEndpoints.Available(db,tenant,center,DateTimeOffset.UtcNow,PlaybackAccess.Region(http,http.RequestServices.GetRequiredService<IConfiguration>())).CountAsync(x=>ids.Contains(x.Id),ct)!=ids.Length)
            return Results.NotFound();
        try
        {
            await db.DiscoverySelections.Where(x=>x.TenantId==tenant && x.CenterId==center).ExecuteDeleteAsync(ct);
            await db.DiscoverySelections.AddRangeAsync(ids.Select((id,i)=>new DiscoverySelection {TenantId=tenant,CenterId=center,ContentId=id,Position=i+1}),ct);
            await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
        }
        catch(DbUpdateException) { return Results.Conflict(); }
        return Results.NoContent();
    }
}
