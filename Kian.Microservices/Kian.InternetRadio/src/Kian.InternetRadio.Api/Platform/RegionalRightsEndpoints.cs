#nullable enable
using System.Security.Claims;
using Kian.InternetRadio.Api.Tenancy;
using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Api.Platform;
public static class RegionalRightsEndpoints
{
    public static void Map(RouteGroupBuilder group)
    {
        group.MapGet("/contents/{content:guid}/rights/regions",Read);
        group.MapPut("/contents/{content:guid}/rights/regions",Save);
    }
    private static Task<bool> Allowed(TenantPermissionService permissions,ClaimsPrincipal user,Guid tenant,CancellationToken ct)=>
        permissions.AllowsAsync(user,tenant,TenantPermissions.ContentRightsManage,null,ct);
    public sealed record Request(string[] Countries,byte[] RowVersion);
    private static async Task<IResult> Read(Guid tenant,Guid content,LibraryDbContext db,TenantPermissionService permissions,
        ClaimsPrincipal user,HttpContext http,CancellationToken ct)
    {
        if(!await Allowed(permissions,user,tenant,ct))return Results.NotFound();
        var item=await db.Contents.AsNoTracking().SingleOrDefaultAsync(x=>x.TenantId==tenant && x.Id==content,ct);
        if(item is null)return Results.NotFound();
        var countries=await db.RegionalRights.AsNoTracking().Where(x=>x.TenantId==tenant && x.ContentId==content)
            .OrderBy(x=>x.Country).Select(x=>x.Country).ToArrayAsync(ct);
        http.Response.Headers.CacheControl="private, no-store";
        return Results.Ok(new {countries,restricted=countries.Length>0,deliveryMode=countries.Length>0?"BlockedUntilTrustedRegion":"Unrestricted",item.RowVersion});
    }
    private static async Task<IResult> Save(Guid tenant,Guid content,Request input,LibraryDbContext db,
        TenantPermissionService permissions,ClaimsPrincipal user,CancellationToken ct)
    {
        if(!await Allowed(permissions,user,tenant,ct))return Results.NotFound();
        if(input.RowVersion is not {Length:8} || input.Countries is null || input.Countries.Length>249 ||
            input.Countries.Any(x=>!RegionalPriceEndpoints.ValidCountry(x)) ||
            input.Countries.Distinct(StringComparer.Ordinal).Count()!=input.Countries.Length)return Results.BadRequest();
        await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
        var item=await db.Contents.SingleOrDefaultAsync(x=>x.TenantId==tenant && x.Id==content,ct);
        if(item is null)return Results.NotFound();
        if(!string.Equals(item.Status, "Draft", StringComparison.Ordinal) || !item.RowVersion.SequenceEqual(input.RowVersion))return Results.Conflict();
        if(!await db.Rights.AnyAsync(x=>x.TenantId==tenant && x.ContentId==content,ct))return Results.Conflict("Configure content rights first.");
        await db.RegionalRights.Where(x=>x.TenantId==tenant && x.ContentId==content).ExecuteDeleteAsync(ct);
        await db.RegionalRights.AddRangeAsync(input.Countries.Select(x=>new ContentRegionalRight{TenantId=tenant,ContentId=content,Country=x}),ct);
        db.Entry(item).Property(x=>x.Title).IsModified=true;
        try{await db.SaveChangesAsync(ct);await tx.CommitAsync(ct);}catch(DbUpdateException){return Results.Conflict();}
        return Results.Ok(new {item.RowVersion});
    }
}
