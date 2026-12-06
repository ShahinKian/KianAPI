#nullable enable
using System.Security.Claims;
using Kian.InternetRadio.Api.Tenancy;
using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;
namespace Kian.InternetRadio.Api.Platform;
public static class StorageRegionEndpoints
{
    public static void Map(RouteGroupBuilder group)
    {
        group.MapGet("/tenants/{tenant:guid}/region",Read);
        group.MapPut("/tenants/{tenant:guid}/region",Save);
    }
    private static async Task<IResult> Read(Guid tenant,MediaAssetDbContext db,TenantAccess access,ClaimsPrincipal user,HttpContext http,CancellationToken ct)
    {
        if(!await access.Companies(user).AnyAsync(x=>x.PublicId==tenant,ct))return Results.NotFound();
        var row=await db.StorageRegions.AsNoTracking().SingleOrDefaultAsync(x=>x.TenantId==tenant,ct);
        http.Response.Headers.CacheControl="private, no-store";
        return Results.Ok(new {country=row?.Country,rowVersion=row?.RowVersion,scope="UploadAdmissionAndHlsReads"});
    }
    public sealed record Request(string Country,byte[]? RowVersion);
    private static async Task<IResult> Save(Guid tenant,Request input,MediaAssetDbContext db,TenantAccess access,ClaimsPrincipal user,CancellationToken ct)
    {
        if(!await access.Companies(user).AnyAsync(x=>x.PublicId==tenant,ct))return Results.NotFound();
        if(!RegionalPriceEndpoints.ValidCountry(input.Country) || (input.RowVersion is not null && input.RowVersion.Length!=8) ||
            !long.TryParse(user.FindFirst(ClaimTypes.NameIdentifier)?.Value,out var actor)||actor<=0)return Results.BadRequest();
        await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
        var row=await db.StorageRegions.SingleOrDefaultAsync(x=>x.TenantId==tenant,ct);
        if(row is null?input.RowVersion is not null:input.RowVersion is null||!row.RowVersion.SequenceEqual(input.RowVersion))return Results.Conflict();
        if(!await db.StorageLocations.AnyAsync(x=>x.Country==input.Country && x.Enabled && !x.IsArchive,ct))return Results.Conflict("No enabled storage in country.");
        // Do not silently relocate existing objects or reservations.
        if(await db.Assets.AnyAsync(x=>x.TenantId==tenant && !db.StorageLocations.Any(l=>l.Code==x.StorageLocationCode && l.Country==input.Country),ct) ||
            await db.Variants.AnyAsync(x=>x.TenantId==tenant && !db.StorageLocations.Any(l=>l.Code==x.StorageLocationCode && l.Country==input.Country),ct) ||
            await db.Replicas.AnyAsync(x=>x.TenantId==tenant && !db.StorageLocations.Any(l=>l.Code==x.DestinationCode && l.Country==input.Country),ct) ||
            await db.VariantReplicas.AnyAsync(x=>x.TenantId==tenant && !db.StorageLocations.Any(l=>l.Code==x.DestinationCode && l.Country==input.Country),ct) ||
            await db.Relocations.AnyAsync(x=>x.TenantId==tenant && x.Status!="Released",ct) ||
            await db.VariantRelocations.AnyAsync(x=>x.TenantId==tenant && x.Status!="Released",ct) ||
            await db.StoragePlacements.AnyAsync(x=>x.TenantId==tenant && !db.StorageLocations.Any(l=>l.Code==x.LocationCode && l.Country==input.Country),ct))
            return Results.Conflict("Existing storage or relocation conflicts with requested country.");
        if(row is null){row=new TenantStorageRegion{TenantId=tenant};db.StorageRegions.Add(row);}
        row.Country=input.Country;row.ActorId=actor;row.UpdatedUtc=DateTimeOffset.UtcNow;
        try{await db.SaveChangesAsync(ct);await tx.CommitAsync(ct);}catch(DbUpdateException){return Results.Conflict();}
        return Results.Ok(new {row.Country,row.RowVersion});
    }
}
