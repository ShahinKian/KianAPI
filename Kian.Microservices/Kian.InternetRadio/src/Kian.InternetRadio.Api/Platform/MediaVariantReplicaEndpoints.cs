using System.Security.Claims;
using Kian.InternetRadio.Api.Platform.Infrastructure;
using Kian.InternetRadio.Api.Tenancy;
using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Api.Platform;

public static class MediaVariantReplicaEndpoints
{
    public static void Map(WebApplication app)
    {
        var g=app.MapGroup("/api/v1/tenants/{tenant:guid}/media-variant-replicas")
            .RequireAuthorization("PlatformAdmin").RequireRateLimiting("tenant-api");
        g.MapGet("/",List);
        g.MapPost("/variants/{variant:guid}",Queue);
        g.MapPost("/{id:guid}/retry",Retry);
    }
    private static Task<bool> Allowed(TenantAccess access,ClaimsPrincipal user,Guid tenant,CancellationToken ct)=>
        access.Companies(user).AnyAsync(x=>x.PublicId==tenant,ct);
    public sealed record Request(string DestinationCode);
    private static async Task<IResult> Queue(Guid tenant,Guid variant,Request input,MediaAssetDbContext db,
        MediaStorageRouter router,MediaStorageQuota quota,TenantAccess access,ClaimsPrincipal user,CancellationToken ct)
    {
        if(!await Allowed(access,user,tenant,ct)) return Results.NotFound();
        if(string.IsNullOrWhiteSpace(input.DestinationCode) || !router.Contains(input.DestinationCode)) return Results.BadRequest();
        var limit=await quota.LimitAsync(tenant,ct);
        await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
        var row=await db.Variants.SingleOrDefaultAsync(x=>x.TenantId==tenant && x.Id==variant && x.Format=="HLS" && x.IsActive,ct);
        if(row is null) return Results.NotFound();
        if(row.SizeBytes<=0 || row.StorageLocationCode==input.DestinationCode ||
            row.ObjectPrefix!=$"tenants/{tenant:D}/assets/{row.AssetId:D}/hls/{row.Id:D}/" ||
            !await db.Assets.AnyAsync(x=>x.TenantId==tenant && x.Id==row.AssetId && x.Status=="Ready",ct))
            return Results.Conflict();
        var existing=await db.VariantReplicas.SingleOrDefaultAsync(x=>x.TenantId==tenant && x.VariantId==variant && x.DestinationCode==input.DestinationCode,ct);
        if(existing is not null) return Results.Ok(existing);
        if(!await quota.CanReserveAsync(db,tenant,row.SizeBytes,limit,ct) ||
            !await StorageAdmission.FitsAsync(db,input.DestinationCode,row.SizeBytes,ct)) return Results.Conflict("Insufficient capacity.");
        var copy=new MediaVariantReplica { TenantId=tenant,AssetId=row.AssetId,VariantId=row.Id,
            SourceCode=row.StorageLocationCode,DestinationCode=input.DestinationCode,SizeBytes=row.SizeBytes,CreatedUtc=DateTimeOffset.UtcNow };
        db.VariantReplicas.Add(copy); await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
        return Results.Accepted(value:copy);
    }
    private static async Task<IResult> List(Guid tenant,MediaAssetDbContext db,TenantAccess access,ClaimsPrincipal user,
        CancellationToken ct,int page=1,int size=25)
    {
        if(!await Allowed(access,user,tenant,ct)) return Results.NotFound();
        if(page is <1 or >100000 || size is <1 or >100) return Results.BadRequest();
        return Results.Ok(await db.VariantReplicas.AsNoTracking().Where(x=>x.TenantId==tenant)
            .OrderByDescending(x=>x.CreatedUtc).ThenBy(x=>x.Id).Skip((page-1)*size).Take(size).ToListAsync(ct));
    }
    public sealed record RetryRequest(byte[] RowVersion);
    private static async Task<IResult> Retry(Guid tenant,Guid id,RetryRequest input,MediaAssetDbContext db,TenantAccess access,ClaimsPrincipal user,CancellationToken ct)
    {
        if(!await Allowed(access,user,tenant,ct)) return Results.NotFound();
        var row=await db.VariantReplicas.SingleOrDefaultAsync(x=>x.TenantId==tenant && x.Id==id,ct);
        if(row is null) return Results.NotFound();
        if(row.Status!="Failed" || row.LeaseId!=null || await db.ReplicaDisposals.AnyAsync(x=>x.TenantId==tenant && x.Kind=="HLS" && x.ReplicaId==id && x.Status=="Held",ct) || input.RowVersion is null || !row.RowVersion.SequenceEqual(input.RowVersion)) return Results.Conflict();
        row.Status="Queued"; row.Attempts=0; row.Error=null;
        try { await db.SaveChangesAsync(ct); } catch(DbUpdateConcurrencyException) { return Results.Conflict(); }
        return Results.Accepted(value:row);
    }
}
