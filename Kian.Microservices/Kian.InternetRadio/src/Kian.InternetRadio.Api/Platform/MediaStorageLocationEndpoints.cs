using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Api.Platform;

public static class MediaStorageLocationEndpoints
{
    public static void Map(WebApplication app)
    {
        app.MapGet("/api/v1/media-storage/locations",List).RequireAuthorization("PlatformAdmin").RequireRateLimiting("tenant-api");
    }
    private static async Task<IResult> List(MediaAssetDbContext db,CancellationToken ct)
    {
        var locations=await db.StorageLocations.AsNoTracking().OrderBy(x=>x.Code).ToListAsync(ct);
        var original=await db.Assets.Where(x=>x.Status!="Deleted").GroupBy(x=>x.StorageLocationCode)
            .Select(g=>new { Code=g.Key,Bytes=g.Sum(x=>x.SizeBytes),Reserved=g.Sum(x=>x.ReservedDerivativeBytes) }).ToListAsync(ct);
        var derived=await db.Variants.GroupBy(x=>x.StorageLocationCode)
            .Select(g=>new { Code=g.Key,Bytes=g.Sum(x=>x.SizeBytes) }).ToListAsync(ct);
        return Results.Ok(locations.Select(x=>new { x.Code,x.Name,x.Enabled,x.CapacityBytes,
            originalBytes=original.FirstOrDefault(a=>a.Code==x.Code)?.Bytes??0,
            reservedBytes=original.FirstOrDefault(a=>a.Code==x.Code)?.Reserved??0,
            variantBytes=derived.FirstOrDefault(a=>a.Code==x.Code)?.Bytes??0 }));
    }
}
