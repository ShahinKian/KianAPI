#nullable enable
using System.Security.Claims;
using Kian.InternetRadio.Api.Tenancy;
using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Api.Platform;

// Consumer discovery: metadata only, never grants playback or exposes storage keys.
public static class OnDemandCatalogEndpoints
{
    public static void Map(RouteGroupBuilder group)
    {
        AudienceEntitlement.Map(group);
        PersonalLibraryEndpoints.Map(group);
        PersonalPlaylistEndpoints.Map(group);
        OnDemandStructureEndpoints.Map(group);
        OnDemandDiscoveryEndpoints.Map(group);
        group.MapGet("/centers/{center:guid}/on-demand",Browse);
        group.MapGet("/centers/{center:guid}/on-demand/{content:guid}/regional-availability",RegionalAvailability);
        group.MapGet("/centers/{center:guid}/on-demand/{content:guid}",Detail);
    }

    internal static IQueryable<LibraryContent> Available(LibraryDbContext db,Guid tenant,Guid center,DateTimeOffset now,string? country=null) =>
        Licensed(db,tenant,center,now,country).Where(x=>x.MediaKind=="Audio" || x.MediaKind=="Video");

    internal static IQueryable<LibraryContent> Licensed(LibraryDbContext db,Guid tenant,Guid center,DateTimeOffset now,string? country=null) =>
        db.Contents.AsNoTracking().Where(x=>x.TenantId==tenant && x.Status=="Published" &&
            (!db.RegionalRights.Any(g=>g.TenantId==tenant && g.ContentId==x.Id) ||
                (country!=null && db.RegionalRights.Any(g=>g.TenantId==tenant && g.ContentId==x.Id && g.Country==country) &&
                 !db.DrmProtectionPolicies.Any(p=>p.TenantId==tenant && p.Required))) &&
            db.Publications.Any(p=>p.TenantId==tenant && p.CenterId==center && p.ContentId==x.Id &&
                p.Enabled && p.StartUtc<=now && (p.EndUtc==null || p.EndUtc>now)) &&
            db.Rights.Any(r=>r.TenantId==tenant && r.ContentId==x.Id && r.AllowOnDemand &&
                r.ValidFromUtc<=now && (r.ValidUntilUtc==null || r.ValidUntilUtc>now)));

    private static async Task<IResult> RegionalAvailability(Guid tenant,Guid center,Guid content,LibraryDbContext db,TenantAccess access,
        ClaimsPrincipal user,HttpContext http,CancellationToken ct)
    {
        if(!await access.Centers(user,tenant).AnyAsync(x=>x.PublicId==center,ct)) return Results.NotFound();
        var now=DateTimeOffset.UtcNow;
        if(!await db.Contents.AnyAsync(x=>x.TenantId==tenant && x.Id==content && x.Status=="Published" &&
            (x.MediaKind=="Audio" || x.MediaKind=="Video") &&
            db.Publications.Any(p=>p.TenantId==tenant && p.CenterId==center && p.ContentId==content && p.Enabled &&
                p.StartUtc<=now && (p.EndUtc==null || p.EndUtc>now)) &&
            db.Rights.Any(r=>r.TenantId==tenant && r.ContentId==content && r.AllowOnDemand &&
                r.ValidFromUtc<=now && (r.ValidUntilUtc==null || r.ValidUntilUtc>now)),ct))return Results.NotFound();
        var country=http.Items[Kian.InternetRadio.Api.Platform.Infrastructure.TrustedRegionMiddleware.ItemKey] as string;
        var regions=await db.RegionalRights.AsNoTracking().Where(x=>x.TenantId==tenant && x.ContentId==content)
            .Select(x=>x.Country).ToArrayAsync(ct);
        http.Response.Headers.CacheControl="private, no-store";
        if(regions.Length>0 && !Kian.Core.Globalization.TrustedRegion.Allows(regions,country))return Results.NotFound();
        return Results.Ok(new {regionMatched=regions.Length>0,restricted=regions.Length>0,deliveryRegionGateOpen=regions.Length==0 || PlaybackAccess.Region(http,http.RequestServices.GetRequiredService<IConfiguration>()) is not null});
    }

    private static async Task<IResult> Browse(Guid tenant,Guid center,LibraryDbContext db,TenantAccess access,
        ClaimsPrincipal user,HttpContext http,CancellationToken ct,string? mediaKind=null,string? q=null,int page=1,int size=24)
    {
        if(!await access.Centers(user,tenant).AnyAsync(x=>x.PublicId==center,ct)) return Results.NotFound();
        if(page is <1 or >1000 || size is <1 or >100 || (mediaKind is not null && mediaKind is not ("Audio" or "Video")) ||
            q?.Length>100) return Results.BadRequest();
        var actor=AudienceEntitlement.Actor(user);if(actor<=0)return Results.NotFound();
        var now=DateTimeOffset.UtcNow;
        var query=LocalizedContent.Project(db,Available(db,tenant,center,now,PlaybackAccess.Region(http,http.RequestServices.GetRequiredService<IConfiguration>())),http);
        if(mediaKind is not null) query=query.Where(x=>x.MediaKind==mediaKind);
        if(!string.IsNullOrWhiteSpace(q))
        {
            var term=q.Trim();
            query=query.Where(x=>x.Title.Contains(term) || x.Description.Contains(term));
        }
        var rows=await query.OrderByDescending(x=>x.CreatedUtc).ThenBy(x=>x.Id)
            .Skip((page-1)*size).Take(size+1)
            .Select(x=>new {x.Id,x.Title,x.Description,x.Kind,x.Structure,x.MediaKind,x.Language,x.DurationMilliseconds,x.CreatedUtc,x.TranslationCulture})
            .ToListAsync(ct);
        http.Response.Headers.CacheControl="private, no-store";
        var visible=rows.Take(size).ToArray();
        var statuses=await AudienceEntitlement.ReadAsync(db,tenant,actor,visible.Select(x=>x.Id),now,ct);
        return Results.Ok(new {page,size,hasMore=rows.Count>size,items=visible.Select(x=>new {x.Id,x.Title,x.Description,x.Kind,x.Structure,x.MediaKind,x.Language,x.DurationMilliseconds,x.CreatedUtc,x.TranslationCulture,access=statuses.GetValueOrDefault(x.Id)})});
    }

    private static async Task<IResult> Detail(Guid tenant,Guid center,Guid content,LibraryDbContext db,TenantAccess access,
        ClaimsPrincipal user,HttpContext http,CancellationToken ct)
    {
        if(!await access.Centers(user,tenant).AnyAsync(x=>x.PublicId==center,ct)) return Results.NotFound();
        var actor=AudienceEntitlement.Actor(user);if(actor<=0)return Results.NotFound();
        var now=DateTimeOffset.UtcNow;
        var row=await LocalizedContent.Project(db,Available(db,tenant,center,now,PlaybackAccess.Region(http,http.RequestServices.GetRequiredService<IConfiguration>())).Where(x=>x.Id==content),http)
            .Select(x=>new {x.Id,x.Title,x.Description,x.Kind,x.Structure,x.MediaKind,x.Language,x.DurationMilliseconds,x.CreatedUtc,x.TranslationCulture})
            .SingleOrDefaultAsync(ct);
        if(row is null) return Results.NotFound();
        http.Response.Headers.CacheControl="private, no-store";
        var statuses=await AudienceEntitlement.ReadAsync(db,tenant,actor,new[]{row.Id},now,ct);
        return Results.Ok(new {row.Id,row.Title,row.Description,row.Kind,row.Structure,row.MediaKind,row.Language,row.DurationMilliseconds,row.CreatedUtc,row.TranslationCulture,access=statuses.GetValueOrDefault(row.Id)});
    }
}
