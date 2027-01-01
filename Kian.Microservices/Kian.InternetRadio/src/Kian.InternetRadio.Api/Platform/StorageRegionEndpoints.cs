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
        group.MapGet("/tenants/{tenant:guid}/region/audit",Audit);
        group.MapPut("/tenants/{tenant:guid}/region",Save);
    }
    private static async Task<IResult> Read(Guid tenant,MediaAssetDbContext db,TenantAccess access,ClaimsPrincipal user,HttpContext http,CancellationToken ct)
    {
        if(!await access.Companies(user).AnyAsync(x=>x.PublicId==tenant,ct))return Results.NotFound();
        var row=await db.StorageRegions.AsNoTracking().SingleOrDefaultAsync(x=>x.TenantId==tenant,ct);
        http.Response.Headers.CacheControl="private, no-store";
        return Results.Ok(new {country=row?.Country,rowVersion=row?.RowVersion,scope="MediaStoragePaths"});
    }
    private static async Task<IResult> Audit(Guid tenant,MediaAssetDbContext db,TenantAccess access,ClaimsPrincipal user,HttpContext http,
        CancellationToken ct,string kind="Original",int page=1,int size=50)
    {
        if(!await access.Companies(user).AnyAsync(x=>x.PublicId==tenant,ct))return Results.NotFound();
        if(page is <1 or >1000 || size is <1 or >100 || kind is not ("Original" or "Variant" or "Replica" or "VariantReplica" or "Quarantine"))
            return Results.BadRequest();
        http.Response.Headers.CacheControl="private, no-store";
        var policy=await db.StorageRegions.AsNoTracking().SingleOrDefaultAsync(x=>x.TenantId==tenant,ct);
        if(policy is null)return Results.Ok(new {configured=false,kind,page,size,hasMore=false,items=Array.Empty<object>()});
        var country=policy.Country;
        var allowed=db.StorageLocations.Where(x=>x.Country==country).Select(x=>x.Code);
        var query=kind switch
        {
            "Original"=>db.Assets.AsNoTracking().Where(x=>x.TenantId==tenant && x.Status!="Deleted" && !allowed.Contains(x.StorageLocationCode))
                .Select(x=>new AuditItem(x.Id,x.StorageLocationCode,x.SizeBytes)),
            "Variant"=>db.Variants.AsNoTracking().Where(x=>x.TenantId==tenant && !allowed.Contains(x.StorageLocationCode))
                .Select(x=>new AuditItem(x.Id,x.StorageLocationCode,x.SizeBytes)),
            "Replica"=>db.Replicas.AsNoTracking().Where(x=>x.TenantId==tenant && !allowed.Contains(x.DestinationCode))
                .Select(x=>new AuditItem(x.Id,x.DestinationCode,x.SizeBytes)),
            "VariantReplica"=>db.VariantReplicas.AsNoTracking().Where(x=>x.TenantId==tenant && !allowed.Contains(x.DestinationCode))
                .Select(x=>new AuditItem(x.Id,x.DestinationCode,x.SizeBytes)),
            _=>db.Quarantine.AsNoTracking().Where(x=>x.TenantId==tenant && x.Status=="Held" && !allowed.Contains(x.StorageLocationCode))
                .Select(x=>new AuditItem(x.Id,x.StorageLocationCode,x.SizeBytes))
        };
        var rows=await query.OrderBy(x=>x.Id).Skip((page-1)*size).Take(size+1).ToListAsync(ct);
        return Results.Ok(new {configured=true,country,kind,page,size,hasMore=rows.Count>size,items=rows.Take(size)});
    }
    private sealed record AuditItem(Guid Id,string LocationCode,long SizeBytes);
    public sealed record Request(string Country,byte[]? RowVersion);
    private static async Task<IResult> Save(Guid tenant,Request input,MediaAssetDbContext db,TenantAccess access,ClaimsPrincipal user,CancellationToken ct)
    {
        if(!await access.Companies(user).AnyAsync(x=>x.PublicId==tenant,ct))return Results.NotFound();
        if(!RegionalPriceEndpoints.ValidCountry(input.Country) || (input.RowVersion is not null && input.RowVersion.Length!=8) ||
            !long.TryParse(user.FindFirst(ClaimTypes.NameIdentifier)?.Value, System.Globalization.CultureInfo.InvariantCulture,out var actor)||actor<=0)return Results.BadRequest();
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
            await db.Quarantine.AnyAsync(x=>x.TenantId==tenant && x.Status=="Held" && !db.StorageLocations.Any(l=>l.Code==x.StorageLocationCode && l.Country==input.Country),ct) ||
            await db.StoragePlacements.AnyAsync(x=>x.TenantId==tenant && !db.StorageLocations.Any(l=>l.Code==x.LocationCode && l.Country==input.Country),ct))
            return Results.Conflict("Existing storage or relocation conflicts with requested country.");
        if(row is null){row=new TenantStorageRegion{TenantId=tenant};db.StorageRegions.Add(row);}
        row.Country=input.Country;row.ActorId=actor;row.UpdatedUtc=DateTimeOffset.UtcNow;
        try{await db.SaveChangesAsync(ct);await tx.CommitAsync(ct);}catch(DbUpdateException){return Results.Conflict();}
        return Results.Ok(new {row.Country,row.RowVersion});
    }
}
