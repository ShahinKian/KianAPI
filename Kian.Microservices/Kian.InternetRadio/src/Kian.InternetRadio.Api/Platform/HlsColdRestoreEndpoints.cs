using System.Security.Claims;
using Kian.InternetRadio.Api.Platform.Infrastructure;
using Kian.InternetRadio.Api.Tenancy;
using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Api.Platform;

public static class HlsColdRestoreEndpoints
{
    public static void Map(WebApplication app)
    {
        var g=app.MapGroup("/api/v1/tenants/{tenant:guid}/hls-cold-restores")
            .RequireAuthorization("PlatformAdmin").RequireRateLimiting("tenant-api");
        g.MapGet("/",List);
        g.MapPost("/replicas/{replica:guid}",Queue);
    }
    private static Task<bool> Allowed(TenantAccess access,ClaimsPrincipal user,Guid tenant,CancellationToken ct)=>
        access.Companies(user).AnyAsync(x=>x.PublicId==tenant,ct);
    private static async Task<IResult> List(Guid tenant,MediaAssetDbContext db,TenantAccess access,ClaimsPrincipal user,CancellationToken ct,int page=1,int size=25)
    {
        if(!await Allowed(access,user,tenant,ct)) return Results.NotFound();
        if(page is <1 or >100000 || size is <1 or >100) return Results.BadRequest();
        return Results.Ok(await db.HlsColdRestores.AsNoTracking().Where(x=>x.TenantId==tenant)
            .OrderByDescending(x=>x.CreatedUtc).ThenBy(x=>x.Id).Skip((page-1)*size).Take(size).ToListAsync(ct));
    }
    public sealed record Request(int Days=3,string Tier="Standard");
    private static async Task<IResult> Queue(Guid tenant,Guid replica,Request input,MediaAssetDbContext db,
        MediaStorageRouter router,TenantAccess access,ClaimsPrincipal user,IConfiguration config,CancellationToken ct)
    {
        if(!await Allowed(access,user,tenant,ct)) return Results.NotFound();
        if(!config.GetValue<bool>("MediaMaintenance:HlsColdRestoreEnabled")) return Results.StatusCode(503);
        if(input.Days is <1 or >7 || input.Tier is not ("Standard" or "Bulk") ||
            !long.TryParse(user.FindFirst(ClaimTypes.NameIdentifier)?.Value, System.Globalization.CultureInfo.InvariantCulture,out var actor)) return Results.BadRequest();
        await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
        var copy=await db.VariantReplicas.AsNoTracking().SingleOrDefaultAsync(x=>x.TenantId==tenant && x.Id==replica &&
            x.Purpose=="Archive" && x.Status=="Verified",ct);
        if(copy is null) return Results.NotFound();
        if(copy.ObjectCount is <1 or >10000 || copy.SizeBytes<=0 || !router.Contains(copy.DestinationCode) ||
            !config.GetValue<bool>($"Storage:Locations:{copy.DestinationCode}:ColdRestoreEnabled") ||
            !await StorageRegionPolicy.AllowsAsync(db,tenant,copy.DestinationCode,ct) ||
            !await db.StorageLocations.AnyAsync(x=>x.Code==copy.DestinationCode && x.IsArchive && x.Enabled,ct) ||
            !await db.Variants.AnyAsync(x=>x.TenantId==tenant && x.Id==copy.VariantId && x.AssetId==copy.AssetId && x.SizeBytes==copy.SizeBytes,ct) ||
            await db.ReplicaDisposals.AnyAsync(x=>x.TenantId==tenant && x.Kind=="HLS" && x.ReplicaId==replica && x.Status=="Held",ct))
            return Results.Conflict("Archive replica unavailable or exceeds cold restore object limit.");
        if(await db.ColdTransitions.AnyAsync(x=>x.TenantId==tenant && x.Kind=="HLS" && x.ReplicaId==replica && (x.Status=="Queued" || x.Status=="Tagging"),ct)) return Results.Conflict("Cold transition pending.");
        var now=DateTimeOffset.UtcNow;
        await db.HlsColdRestores.Where(x=>x.TenantId==tenant && x.ReplicaId==replica && x.Status=="Available" &&
            x.AvailableUntilUtc<=now).ExecuteUpdateAsync(s=>s.SetProperty(x=>x.Status,"Expired"),ct);
        var existing=await db.HlsColdRestores.AsNoTracking().SingleOrDefaultAsync(x=>x.TenantId==tenant && x.ReplicaId==replica &&
            (x.Status=="Queued" || x.Status=="Restoring" || x.Status=="Available"),ct);
        if(existing is not null) { await tx.CommitAsync(ct); return Results.Ok(existing); }
        var job=new HlsColdRestore{TenantId=tenant,AssetId=copy.AssetId,VariantId=copy.VariantId,ReplicaId=copy.Id,
            LocationCode=copy.DestinationCode,ObjectPrefix=HlsReplicaWorker.Prefix(copy),SizeBytes=copy.SizeBytes,ObjectCount=copy.ObjectCount,
            Days=input.Days,Tier=input.Tier,CreatedBy=actor,CreatedUtc=now,NextCheckUtc=now};
        db.HlsColdRestores.Add(job); await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
        return Results.Accepted(value:job);
    }
}
