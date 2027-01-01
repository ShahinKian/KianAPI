#nullable enable
using System.Security.Claims;
using Kian.InternetRadio.Api.Tenancy;
using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Api.Platform;

public static class PersonalPlaylistEndpoints
{
    public static void Map(RouteGroupBuilder group)
    {
        var g=group.MapGroup("/centers/{center:guid}/me/playlists");
        g.MapGet("/",List);
        g.MapGet("/{id:guid}",Read);
        g.MapPut("/{id:guid}",Save);
        g.MapDelete("/{id:guid}",Remove);
    }
    private static long Actor(ClaimsPrincipal user)=>long.TryParse(user.FindFirst(ClaimTypes.NameIdentifier)?.Value, System.Globalization.CultureInfo.InvariantCulture,out var id)?id:0;
    private static Task<bool> Allowed(TenantAccess access,ClaimsPrincipal user,Guid tenant,Guid center,CancellationToken ct)=>
        access.Centers(user,tenant).AnyAsync(x=>x.PublicId==center,ct);
    private static IQueryable<PersonalPlaylist> Own(LibraryDbContext db,Guid tenant,Guid center,long actor)=>
        db.PersonalPlaylists.Where(x=>x.TenantId==tenant && x.CenterId==center && x.UserId==actor);
    private static IQueryable<PersonalPlaylistItem> Items(LibraryDbContext db,Guid tenant,Guid center,long actor,Guid id)=>
        db.PersonalPlaylistItems.Where(x=>x.TenantId==tenant && x.CenterId==center && x.UserId==actor && x.PlaylistId==id);
    private static async Task<IResult> List(Guid tenant,Guid center,LibraryDbContext db,TenantAccess access,ClaimsPrincipal user,
        HttpContext http,CancellationToken ct,int page=1,int size=24)
    {
        var actor=Actor(user);
        if(actor<=0 || !await Allowed(access,user,tenant,center,ct)) return Results.NotFound();
        if(page is <1 or >1000 || size is <1 or >100) return Results.BadRequest();
        var rows=await Own(db,tenant,center,actor).AsNoTracking().OrderByDescending(x=>x.UpdatedUtc).ThenBy(x=>x.Id)
            .Skip((page-1)*size).Take(size+1).Select(x=>new {x.Id,x.Title,x.UpdatedUtc,x.RowVersion}).ToListAsync(ct);
        http.Response.Headers.CacheControl="private, no-store";
        return Results.Ok(new {page,size,hasMore=rows.Count>size,items=rows.Take(size)});
    }
    private static async Task<IResult> Read(Guid tenant,Guid center,Guid id,LibraryDbContext db,TenantAccess access,ClaimsPrincipal user,
        HttpContext http,CancellationToken ct)
    {
        var actor=Actor(user);
        if(actor<=0 || !await Allowed(access,user,tenant,center,ct)) return Results.NotFound();
        await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
        var row=await Own(db,tenant,center,actor).AsNoTracking().SingleOrDefaultAsync(x=>x.Id==id,ct);
        if(row is null) return Results.NotFound();
        var now=DateTimeOffset.UtcNow;
        var available=OnDemandCatalogEndpoints.Available(db,tenant,center,now,PlaybackAccess.Region(http,http.RequestServices.GetRequiredService<IConfiguration>()));
        var localized=LocalizedContent.Project(db,available,http);
        var items=await (from entry in Items(db,tenant,center,actor,id).AsNoTracking()
            join content in available on entry.ContentId equals content.Id into matches
            from content in matches.DefaultIfEmpty()
            orderby entry.Position
            select new {entry.Position,entry.ContentId,available=content!=null,
                title=content==null?null:localized.Where(c=>c.Id==entry.ContentId).Select(c=>c.Title).FirstOrDefault(),mediaKind=content==null?null:content.MediaKind}).ToListAsync(ct);
        var statuses=await AudienceEntitlement.ReadAsync(db,tenant,actor,items.Where(x=>x.available).Select(x=>x.ContentId),now,ct);
        await tx.CommitAsync(ct);
        http.Response.Headers.CacheControl="private, no-store";
        return Results.Ok(new {row.Id,row.Title,row.RowVersion,row.UpdatedUtc,items=items.Select(x=>new {x.Position,x.ContentId,x.available,x.title,x.mediaKind,access=x.available?statuses.GetValueOrDefault(x.ContentId):null})});
    }
    public sealed record SaveRequest(string Title,Guid[] ContentIds,byte[] RowVersion);
    private static async Task<IResult> Save(Guid tenant,Guid center,Guid id,SaveRequest input,LibraryDbContext db,TenantAccess access,
        ClaimsPrincipal user,HttpContext http,CancellationToken ct)
    {
        var actor=Actor(user);
        if(actor<=0 || !await Allowed(access,user,tenant,center,ct)) return Results.NotFound();
        if(id==Guid.Empty || string.IsNullOrWhiteSpace(input.Title) || input.Title.Length>200 || input.ContentIds is null ||
            input.ContentIds.Length>200 || input.ContentIds.Any(x=>x==Guid.Empty) || input.ContentIds.Distinct().Count()!=input.ContentIds.Length ||
            input.RowVersion is null || input.RowVersion.Length is not (0 or 8)) return Results.BadRequest();
        await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
        var own=Own(db,tenant,center,actor);
        var row=await own.SingleOrDefaultAsync(x=>x.Id==id,ct);
        if(row is null)
        {
            if(input.RowVersion.Length!=0) return Results.NotFound();
            if(await own.CountAsync(ct)>=100) return Results.Conflict("Playlist limit reached.");
            row=new PersonalPlaylist {TenantId=tenant,CenterId=center,UserId=actor,Id=id};
            db.PersonalPlaylists.Add(row);
        }
        else if(!row.RowVersion.SequenceEqual(input.RowVersion)) return Results.Conflict("Playlist changed.");
        var ids=input.ContentIds;
        if(await OnDemandCatalogEndpoints.Available(db,tenant,center,DateTimeOffset.UtcNow,PlaybackAccess.Region(http,http.RequestServices.GetRequiredService<IConfiguration>())).CountAsync(x=>ids.Contains(x.Id),ct)!=ids.Length)
            return Results.NotFound();
        row.Title=input.Title.Trim(); row.UpdatedUtc=DateTimeOffset.UtcNow;
        try
        {
            await Items(db,tenant,center,actor,id).ExecuteDeleteAsync(ct);
            await db.PersonalPlaylistItems.AddRangeAsync(ids.Select((content,index)=>new PersonalPlaylistItem
                {TenantId=tenant,CenterId=center,UserId=actor,PlaylistId=id,ContentId=content,Position=index+1}),ct);
            await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
        }
        catch(DbUpdateException) { return Results.Conflict("Playlist changed or could not be saved."); }
        http.Response.Headers.CacheControl="private, no-store";
        return Results.Ok(new {row.Id,row.RowVersion,row.UpdatedUtc});
    }
    private static async Task<IResult> Remove(Guid tenant,Guid center,Guid id,string version,LibraryDbContext db,TenantAccess access,
        ClaimsPrincipal user,CancellationToken ct)
    {
        var actor=Actor(user);
        if(actor<=0 || !await Allowed(access,user,tenant,center,ct)) return Results.NotFound();
        var bytes=new byte[8];
        if(!Convert.TryFromBase64String(version,bytes,out var count) || count!=8) return Results.BadRequest();
        var row=await Own(db,tenant,center,actor).SingleOrDefaultAsync(x=>x.Id==id,ct);
        if(row is null) return Results.NotFound();
        if(!row.RowVersion.SequenceEqual(bytes)) return Results.Conflict("Playlist changed.");
        db.PersonalPlaylists.Remove(row);
        try { await db.SaveChangesAsync(ct); }
        catch(DbUpdateConcurrencyException) { return Results.Conflict(); }
        return Results.NoContent();
    }
}
