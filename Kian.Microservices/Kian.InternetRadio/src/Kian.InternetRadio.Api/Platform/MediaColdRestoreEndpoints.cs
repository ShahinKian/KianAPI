using System.Security.Claims;
using Kian.InternetRadio.Api.Platform.Infrastructure;
using Kian.InternetRadio.Api.Tenancy;
using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Api.Platform;

public static class MediaColdRestoreEndpoints
{
    public static void Map(WebApplication app)
    {
        var g=app.MapGroup("/api/v1/tenants/{tenant:guid}/media-cold-restores")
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
        return Results.Ok(await db.ColdRestores.AsNoTracking().Where(x=>x.TenantId==tenant)
            .OrderByDescending(x=>x.CreatedUtc).ThenBy(x=>x.Id).Skip((page-1)*size).Take(size).ToListAsync(ct));
    }
    public sealed record Request(int Days=3,string Tier="Standard");
    private static async Task<IResult> Queue(Guid tenant,Guid replica,Request input,MediaAssetDbContext db,
        MediaStorageRouter router,TenantAccess access,ClaimsPrincipal user,IConfiguration config,CancellationToken ct)
    {
        if(!await Allowed(access,user,tenant,ct)) return Results.NotFound();
        if(!config.GetValue<bool>("MediaMaintenance:ColdRestoreEnabled")) return Results.StatusCode(503);
        if(input.Days is <1 or >7 || input.Tier is not ("Standard" or "Bulk") ||
            !long.TryParse(user.FindFirst(ClaimTypes.NameIdentifier)?.Value,out var actor)) return Results.BadRequest();
        await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
        var copy=await db.Replicas.AsNoTracking().SingleOrDefaultAsync(x=>x.TenantId==tenant && x.Id==replica && x.Status=="Verified",ct);
        if(copy is null) return Results.NotFound();
        if(!router.Contains(copy.DestinationCode) || !config.GetValue<bool>($"Storage:Locations:{copy.DestinationCode}:ColdRestoreEnabled") ||
            !await db.StorageLocations.AnyAsync(x=>x.Code==copy.DestinationCode && x.IsArchive && x.Enabled,ct) ||
            !await db.Assets.AnyAsync(x=>x.TenantId==tenant && x.Id==copy.AssetId && x.Status=="Ready" &&
                x.SizeBytes==copy.SizeBytes && x.Sha256==copy.Sha256,ct) ||
            await db.ReplicaDisposals.AnyAsync(x=>x.TenantId==tenant && x.Kind=="Original" && x.ReplicaId==replica && x.Status=="Held",ct))
            return Results.Conflict("Cold archive replica unavailable.");
        var now=DateTimeOffset.UtcNow;
        await db.ColdRestores.Where(x=>x.TenantId==tenant && x.ReplicaId==replica && x.Status=="Available" &&
            x.AvailableUntilUtc<=now).ExecuteUpdateAsync(s=>s.SetProperty(x=>x.Status,"Expired"),ct);
        var existing=await db.ColdRestores.AsNoTracking().SingleOrDefaultAsync(x=>x.TenantId==tenant &&
            x.ReplicaId==replica && (x.Status=="Queued" || x.Status=="Restoring" || x.Status=="Available"),ct);
        if(existing is not null) { await tx.CommitAsync(ct); return Results.Ok(existing); }
        var job=new MediaColdRestore{TenantId=tenant,AssetId=copy.AssetId,ReplicaId=copy.Id,
            LocationCode=copy.DestinationCode,ObjectKey=MediaReplicaWorker.Key(copy),SizeBytes=copy.SizeBytes,Sha256=copy.Sha256,
            Days=input.Days,Tier=input.Tier,CreatedBy=actor,CreatedUtc=now,NextCheckUtc=now};
        db.ColdRestores.Add(job); await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
        return Results.Accepted(value:job);
    }
}
