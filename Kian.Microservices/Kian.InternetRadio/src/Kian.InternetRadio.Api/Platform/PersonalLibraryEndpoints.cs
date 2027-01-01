#nullable enable
using System.Security.Claims;
using Kian.InternetRadio.Api.Tenancy;
using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Api.Platform;

public static class PersonalLibraryEndpoints
{
    public static void Map(RouteGroupBuilder group)
    {
        var g=group.MapGroup("/centers/{center:guid}/me/library");
        g.MapGet("/{kind}",List);
        g.MapPut("/{kind}/{content:guid}",Save);
        g.MapDelete("/{kind}/{content:guid}",Remove);
    }
    private static long Actor(ClaimsPrincipal user)=>
        long.TryParse(user.FindFirst(ClaimTypes.NameIdentifier)?.Value, System.Globalization.CultureInfo.InvariantCulture,out var id)?id:0;
    private static bool Valid(string kind)=>kind is "favorites" or "watchlist";
    private static IQueryable<PersonalLibraryItem> Own(LibraryDbContext db,Guid tenant,Guid center,long actor,string kind)=>
        db.PersonalLibraryItems.Where(x=>x.TenantId==tenant && x.CenterId==center && x.UserId==actor && x.Kind==kind);
    private static Task<bool> Allowed(TenantAccess access,ClaimsPrincipal user,Guid tenant,Guid center,CancellationToken ct)=>
        access.Centers(user,tenant).AnyAsync(x=>x.PublicId==center,ct);

    private static async Task<IResult> List(Guid tenant,Guid center,string kind,LibraryDbContext db,TenantAccess access,
        ClaimsPrincipal user,HttpContext http,CancellationToken ct,int page=1,int size=24)
    {
        var actor=Actor(user);
        if(actor<=0 || !await Allowed(access,user,tenant,center,ct)) return Results.NotFound();
        if(!Valid(kind) || page is <1 or >1000 || size is <1 or >100) return Results.BadRequest();
        var now=DateTimeOffset.UtcNow;
        var rows=await (from saved in Own(db,tenant,center,actor,kind).AsNoTracking()
            join item in LocalizedContent.Project(db,OnDemandCatalogEndpoints.Available(db,tenant,center,now,PlaybackAccess.Region(http,http.RequestServices.GetRequiredService<IConfiguration>())),http)
            on saved.ContentId equals item.Id
            orderby saved.CreatedUtc descending,saved.ContentId
            select new {item.Id,item.Title,item.Description,item.Kind,item.Structure,item.MediaKind,item.Language,
                item.DurationMilliseconds,item.TranslationCulture,SavedUtc=saved.CreatedUtc})
            .Skip((page-1)*size).Take(size+1).ToListAsync(ct);
        http.Response.Headers.CacheControl="private, no-store";
        var visible=rows.Take(size).ToArray();
        var statuses=await AudienceEntitlement.ReadAsync(db,tenant,actor,visible.Select(x=>x.Id),now,ct);
        return Results.Ok(new {page,size,hasMore=rows.Count>size,items=visible.Select(x=>new {x.Id,x.Title,x.Description,x.Kind,x.Structure,x.MediaKind,x.Language,x.DurationMilliseconds,x.TranslationCulture,x.SavedUtc,access=statuses.GetValueOrDefault(x.Id)})});
    }

    private static async Task<IResult> Save(Guid tenant,Guid center,string kind,Guid content,LibraryDbContext db,TenantAccess access,
        ClaimsPrincipal user,HttpContext http,CancellationToken ct)
    {
        var actor=Actor(user);
        if(actor<=0 || !await Allowed(access,user,tenant,center,ct)) return Results.NotFound();
        if(!Valid(kind)) return Results.BadRequest();
        await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
        if(!await OnDemandCatalogEndpoints.Available(db,tenant,center,DateTimeOffset.UtcNow,PlaybackAccess.Region(http,http.RequestServices.GetRequiredService<IConfiguration>())).AnyAsync(x=>x.Id==content,ct))
            return Results.NotFound();
        var own=Own(db,tenant,center,actor,kind);
        if(await own.AnyAsync(x=>x.ContentId==content,ct)) return Results.NoContent();
        if(await own.CountAsync(ct)>=1000) return Results.Conflict("Personal library limit reached.");
        db.PersonalLibraryItems.Add(new PersonalLibraryItem {TenantId=tenant,CenterId=center,UserId=actor,
            Kind=kind,ContentId=content,CreatedUtc=DateTimeOffset.UtcNow});
        try { await db.SaveChangesAsync(ct); await tx.CommitAsync(ct); }
        catch(DbUpdateException) { return Results.Conflict("Unable to save personal library item."); }
        return Results.NoContent();
    }

    private static async Task<IResult> Remove(Guid tenant,Guid center,string kind,Guid content,LibraryDbContext db,TenantAccess access,
        ClaimsPrincipal user,CancellationToken ct)
    {
        var actor=Actor(user);
        if(actor<=0 || !await Allowed(access,user,tenant,center,ct)) return Results.NotFound();
        if(!Valid(kind)) return Results.BadRequest();
        await Own(db,tenant,center,actor,kind).Where(x=>x.ContentId==content).ExecuteDeleteAsync(ct);
        return Results.NoContent();
    }
}
