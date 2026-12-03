using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;
using Kian.InternetRadio.Api.Tenancy;
using Kian.InternetRadio.Api.Platform.Infrastructure;

namespace Kian.InternetRadio.Api.Platform;

public static class MediaStorageLocationEndpoints
{
    public static void Map(WebApplication app)
    {
        var g=app.MapGroup("/api/v1/media-storage").RequireAuthorization("PlatformAdmin").RequireRateLimiting("tenant-api");
        g.MapGet("/locations",List);
        g.MapGet("/health",(MediaStorageRouter router,StorageHealthRegistry health)=>Results.Ok(router.Codes.Select(health.Get).ToArray()));
        g.MapPut("/locations/{code}",SaveLocation);
        g.MapPut("/tenants/{tenant:guid}/placement",Place);
    }
    public sealed record LocationRequest(string Name,bool Enabled,long CapacityBytes,byte[]? RowVersion);
    private static async Task<IResult> SaveLocation(string code,LocationRequest input,MediaAssetDbContext db,MediaStorageRouter router,CancellationToken ct)
    {
        if(!router.Contains(code) || string.IsNullOrWhiteSpace(input.Name) || input.Name.Length>100 || input.CapacityBytes<0)
            return Results.BadRequest();
        await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
        var row=await db.StorageLocations.SingleOrDefaultAsync(x=>x.Code==code,ct);
        if(row is null ? input.RowVersion is not null : input.RowVersion is null || !row.RowVersion.SequenceEqual(input.RowVersion))
            return Results.Conflict();
        if(row is null) { row=new MediaStorageLocation { Code=code }; db.StorageLocations.Add(row); }
        row.Name=input.Name.Trim(); row.Enabled=input.Enabled; row.CapacityBytes=input.CapacityBytes;
        await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
        return Results.Ok(row);
    }
    public sealed record PlacementRequest(string LocationCode,byte[]? RowVersion);
    private static async Task<IResult> Place(Guid tenant,PlacementRequest input,MediaAssetDbContext db,MediaStorageRouter router,
        TenantAccess access,ClaimsPrincipal user,CancellationToken ct)
    {
        if(!await access.Companies(user).AnyAsync(x=>x.PublicId==tenant,ct)) return Results.NotFound();
        if(string.IsNullOrWhiteSpace(input.LocationCode) || !router.Contains(input.LocationCode)) return Results.BadRequest();
        await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
        if(!await db.StorageLocations.AnyAsync(x=>x.Code==input.LocationCode && x.Enabled,ct)) return Results.Conflict();
        var row=await db.StoragePlacements.SingleOrDefaultAsync(x=>x.TenantId==tenant,ct);
        if(row is null ? input.RowVersion is not null : input.RowVersion is null || !row.RowVersion.SequenceEqual(input.RowVersion))
            return Results.Conflict();
        if(row is null) { row=new TenantStoragePlacement { TenantId=tenant }; db.StoragePlacements.Add(row); }
        row.LocationCode=input.LocationCode;
        await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
        return Results.Ok(row);
    }
    private static async Task<IResult> List(MediaAssetDbContext db,CancellationToken ct)
    {
        var locations=await db.StorageLocations.AsNoTracking().OrderBy(x=>x.Code).ToListAsync(ct);
        var original=await db.Assets.Where(x=>x.Status!="Deleted").GroupBy(x=>x.StorageLocationCode)
            .Select(g=>new { Code=g.Key,Bytes=g.Sum(x=>x.SizeBytes),Reserved=g.Sum(x=>x.ReservedDerivativeBytes) }).ToListAsync(ct);
        var derived=await db.Variants.GroupBy(x=>x.StorageLocationCode)
            .Select(g=>new { Code=g.Key,Bytes=g.Sum(x=>x.SizeBytes) }).ToListAsync(ct);
        var copies=await db.Replicas.GroupBy(x=>x.DestinationCode)
            .Select(g=>new { Code=g.Key,Bytes=g.Sum(x=>x.SizeBytes) }).ToListAsync(ct);
        return Results.Ok(locations.Select(x=>new { x.Code,x.Name,x.Enabled,x.CapacityBytes,
            originalBytes=original.FirstOrDefault(a=>a.Code==x.Code)?.Bytes??0,
            reservedBytes=original.FirstOrDefault(a=>a.Code==x.Code)?.Reserved??0,
            replicaBytes=copies.FirstOrDefault(a=>a.Code==x.Code)?.Bytes??0,
            variantBytes=derived.FirstOrDefault(a=>a.Code==x.Code)?.Bytes??0 }));
    }
}
