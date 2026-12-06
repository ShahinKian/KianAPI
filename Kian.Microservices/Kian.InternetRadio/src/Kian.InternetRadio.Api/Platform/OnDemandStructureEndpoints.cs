#nullable enable
using System.Security.Claims;
using Kian.InternetRadio.Api.Tenancy;
using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Api.Platform;

public static class OnDemandStructureEndpoints
{
    public static void Map(RouteGroupBuilder group)
    {
        var g=group.MapGroup("/centers/{center:guid}/on-demand/structures");
        g.MapGet("/",Browse);
        g.MapGet("/{parent:guid}/children",Children);
        g.MapGet("/{content:guid}/parents",Parents);
    }
    private static Task<bool> Allowed(TenantAccess access,ClaimsPrincipal user,Guid tenant,Guid center,CancellationToken ct)=>
        access.Centers(user,tenant).AnyAsync(x=>x.PublicId==center,ct);
    private static IQueryable<LibraryContent> Visible(LibraryDbContext db,Guid tenant,Guid center,DateTimeOffset now,string? country)=>
        OnDemandCatalogEndpoints.Licensed(db,tenant,center,now,country).Where(x=>
            x.Structure=="Series" || x.Structure=="Season" || x.Structure=="Collection" ||
            ((x.Structure=="Single" || x.Structure=="Episode") && (x.MediaKind=="Audio" || x.MediaKind=="Video")));
    private static async Task<IResult> Browse(Guid tenant,Guid center,LibraryDbContext db,TenantAccess access,
        ClaimsPrincipal user,HttpContext http,CancellationToken ct,string? structure=null,int page=1,int size=24)
    {
        if(!await Allowed(access,user,tenant,center,ct)) return Results.NotFound();
        if(page is <1 or >1000 || size is <1 or >100 ||
            (structure is not null && structure is not ("Series" or "Season" or "Collection"))) return Results.BadRequest();
        var query=LocalizedContent.Project(db,Visible(db,tenant,center,DateTimeOffset.UtcNow,PlaybackAccess.Region(http,http.RequestServices.GetRequiredService<IConfiguration>())),http).Where(x=>
            x.Structure=="Series" || x.Structure=="Season" || x.Structure=="Collection");
        if(structure is not null) query=query.Where(x=>x.Structure==structure);
        var rows=await query.OrderByDescending(x=>x.CreatedUtc).ThenBy(x=>x.Id).Skip((page-1)*size).Take(size+1)
            .Select(x=>new {x.Id,x.Title,x.Description,x.Structure,x.MediaKind,x.Language,x.TranslationCulture}).ToListAsync(ct);
        http.Response.Headers.CacheControl="private, no-store";
        return Results.Ok(new {page,size,hasMore=rows.Count>size,items=rows.Take(size)});
    }
    private static async Task<IResult> Children(Guid tenant,Guid center,Guid parent,LibraryDbContext db,TenantAccess access,
        ClaimsPrincipal user,HttpContext http,CancellationToken ct,int page=1,int size=50)
    {
        if(!await Allowed(access,user,tenant,center,ct)) return Results.NotFound();
        if(page is <1 or >1000 || size is <1 or >100) return Results.BadRequest();
        var visible=LocalizedContent.Project(db,Visible(db,tenant,center,DateTimeOffset.UtcNow,PlaybackAccess.Region(http,http.RequestServices.GetRequiredService<IConfiguration>())),http);
        var containers=visible.Where(x=>x.Structure=="Series" || x.Structure=="Season" || x.Structure=="Collection");
        var root=await containers.Where(x=>x.Id==parent).Select(x=>new {x.Id,x.Title,x.Structure,x.TranslationCulture}).SingleOrDefaultAsync(ct);
        if(root is null) return Results.NotFound();
        var rows=await (from r in db.Relations.AsNoTracking()
            join p in containers on r.ParentId equals p.Id
            join c in visible on r.ChildId equals c.Id
            where r.TenantId==tenant && r.ParentId==parent &&
                ((p.Structure=="Series" && (c.Structure=="Season" || c.Structure=="Episode")) ||
                 (p.Structure=="Season" && c.Structure=="Episode") ||
                 (p.Structure=="Collection" && (c.Structure=="Single" || c.Structure=="Series" || c.Structure=="Episode")))
            orderby r.Position,c.Id
            select new {c.Id,c.Title,c.Description,c.Structure,c.MediaKind,c.Language,c.DurationMilliseconds,r.Position,c.TranslationCulture})
            .Skip((page-1)*size).Take(size+1).ToListAsync(ct);
        http.Response.Headers.CacheControl="private, no-store";
        return Results.Ok(new {parent=root,page,size,hasMore=rows.Count>size,items=rows.Take(size)});
    }
    private static async Task<IResult> Parents(Guid tenant,Guid center,Guid content,LibraryDbContext db,TenantAccess access,
        ClaimsPrincipal user,HttpContext http,CancellationToken ct,int page=1,int size=24)
    {
        if(!await Allowed(access,user,tenant,center,ct)) return Results.NotFound();
        if(page is <1 or >1000 || size is <1 or >100) return Results.BadRequest();
        var visible=LocalizedContent.Project(db,Visible(db,tenant,center,DateTimeOffset.UtcNow,PlaybackAccess.Region(http,http.RequestServices.GetRequiredService<IConfiguration>())),http);
        if(!await visible.AnyAsync(x=>x.Id==content,ct)) return Results.NotFound();
        var rows=await (from r in db.Relations.AsNoTracking()
            join p in visible on r.ParentId equals p.Id
            join c in visible on r.ChildId equals c.Id
            where r.TenantId==tenant && r.ChildId==content &&
                ((p.Structure=="Series" && (c.Structure=="Season" || c.Structure=="Episode")) ||
                 (p.Structure=="Season" && c.Structure=="Episode") ||
                 (p.Structure=="Collection" && (c.Structure=="Single" || c.Structure=="Series" || c.Structure=="Episode")))
            orderby p.Title,p.Id
            select new {p.Id,p.Title,p.Structure,p.MediaKind,r.Position,p.TranslationCulture})
            .Skip((page-1)*size).Take(size+1).ToListAsync(ct);
        http.Response.Headers.CacheControl="private, no-store";
        return Results.Ok(new {page,size,hasMore=rows.Count>size,items=rows.Take(size)});
    }
}
