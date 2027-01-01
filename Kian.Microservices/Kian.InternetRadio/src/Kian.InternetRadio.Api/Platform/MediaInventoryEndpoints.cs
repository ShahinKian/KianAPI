using System.Security.Claims;
using Kian.InternetRadio.Api.Platform.Infrastructure;
using Kian.InternetRadio.Api.Tenancy;
using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Api.Platform;

public static class MediaInventoryEndpoints
{
    public static void Map(WebApplication app)
    {
        var group=app.MapGroup("/api/v1/tenants/{tenant:guid}/media-inventory")
            .RequireAuthorization("PlatformAdmin").RequireRateLimiting("tenant-api");
        group.MapGet("/objects",Objects);
        group.MapGet("/originals",Originals);
        group.MapGet("/duplicates",Duplicates);
    }

    private static async Task<IResult> Objects(Guid tenant,MediaAssetDbContext db,MediaInventoryService inventory,MediaStorageRouter router,
        TenantAccess access,ClaimsPrincipal user,CancellationToken ct,string? continuation=null,string location="primary")
    {
        if (!await access.Companies(user).AnyAsync(x=>x.PublicId==tenant,ct)) return Results.NotFound();
        if (!router.Contains(location) || continuation?.Length>4096) return Results.BadRequest();
        return Results.Ok(await inventory.ScanAsync(db,tenant,continuation,ct,location));
    }

    private static async Task<IResult> Originals(Guid tenant,MediaAssetDbContext db,MediaStorageRouter router,
        TenantAccess access,ClaimsPrincipal user,CancellationToken ct,int page=1,int size=25)
    {
        if (!await access.Companies(user).AnyAsync(x=>x.PublicId==tenant,ct)) return Results.NotFound();
        if (page is <1 or >100000 || size is <1 or >50) return Results.BadRequest();
        var assets=await db.Assets.AsNoTracking().Where(x=>x.TenantId==tenant && x.Status=="Ready")
            .OrderBy(x=>x.Id).Skip((page-1)*size).Take(size).ToListAsync(ct);
        var result=new List<object>();
        foreach (var asset in assets)
        {
            var target=router.Resolve(asset.StorageLocationCode);
            var store=new MultipartMediaStore(target.Client,target.Options);
            var actual=await store.ObjectSizeAsync(tenant,asset.Id,ct);
            var classification=actual==asset.SizeBytes?"Match":"SizeMismatch";
            if(actual is null)classification="Missing";
            result.Add(new { asset.Id,expectedBytes=asset.SizeBytes,actualBytes=actual,classification });
        }
        return Results.Ok(result);
    }

    private static async Task<IResult> Duplicates(Guid tenant,MediaAssetDbContext db,TenantAccess access,
        ClaimsPrincipal user,CancellationToken ct,int page=1,int size=25)
    {
        if (!await access.Companies(user).AnyAsync(x=>x.PublicId==tenant,ct)) return Results.NotFound();
        if (page is <1 or >100000 || size is <1 or >100) return Results.BadRequest();
        return Results.Ok(await db.Assets.AsNoTracking().Where(x=>x.TenantId==tenant && x.Status=="Ready" && x.Sha256!=null)
            .GroupBy(x=>new { x.Sha256,x.SizeBytes }).Where(g=>g.Count()>1)
            .Select(g=>new { g.Key.Sha256,g.Key.SizeBytes,count=g.Count() })
            .OrderBy(x=>x.Sha256).ThenBy(x=>x.SizeBytes).Skip((page-1)*size).Take(size).ToListAsync(ct));
    }
}
