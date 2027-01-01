using System.Security.Claims;
using Kian.InternetRadio.Api.Platform.Infrastructure;
using Kian.InternetRadio.Api.Tenancy;
using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Api.Platform;

public static class MediaColdTransitionEndpoints
{
    public static void Map(WebApplication app)
    {
        var g=app.MapGroup("/api/v1/tenants/{tenant:guid}/media-cold-transitions")
            .RequireAuthorization("PlatformAdmin").RequireRateLimiting("tenant-api");
        g.MapGet("/",List);
        g.MapPost("/{kind}/{replica:guid}",Queue);
        g.MapPost("/{id:guid}/retry",Retry);
        g.MapPost("/{id:guid}/recheck",Recheck);
    }
    private static Task<bool> Allowed(TenantAccess access,ClaimsPrincipal user,Guid tenant,CancellationToken ct)=>
        access.Companies(user).AnyAsync(x=>x.PublicId==tenant,ct);
    private static async Task<IResult> List(Guid tenant,MediaAssetDbContext db,TenantAccess access,ClaimsPrincipal user,CancellationToken ct,int page=1,int size=25)
    {
        if(!await Allowed(access,user,tenant,ct)) return Results.NotFound();
        if(page is <1 or >100000 || size is <1 or >100) return Results.BadRequest();
        return Results.Ok(await db.ColdTransitions.AsNoTracking().Where(x=>x.TenantId==tenant)
            .OrderByDescending(x=>x.CreatedUtc).ThenBy(x=>x.Id).Skip((page-1)*size).Take(size).ToListAsync(ct));
    }
    public sealed record Request(string StorageClass);
    private static async Task<IResult> Queue(Guid tenant,string kind,Guid replica,Request input,MediaAssetDbContext db,LibraryDbContext library,
        MediaStorageRouter router,TenantAccess access,ClaimsPrincipal user,IConfiguration config,CancellationToken ct)
    {
        if(!await Allowed(access,user,tenant,ct)) return Results.NotFound();
        if(!config.GetValue<bool>("MediaMaintenance:ColdTransitionEnabled")) return Results.StatusCode(503);
        if(kind is not ("Original" or "HLS") || input.StorageClass is not ("GLACIER" or "DEEP_ARCHIVE") ||
            !long.TryParse(user.FindFirst(ClaimTypes.NameIdentifier)?.Value, System.Globalization.CultureInfo.InvariantCulture,out var actor)) return Results.BadRequest();
        await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
        var source=await ColdTransitionEligibility.FindAsync(db,library,config,tenant,kind,replica,ct);
        if(source is null || !router.Contains(source.LocationCode)) return Results.Conflict("Archive eligibility failed.");
        var existing=await db.ColdTransitions.AsNoTracking().SingleOrDefaultAsync(x=>x.TenantId==tenant && x.Kind==kind && x.ReplicaId==replica,ct);
        if(existing is not null) return string.Equals(existing.StorageClass, input.StorageClass, StringComparison.Ordinal)?Results.Ok(existing):Results.Conflict("Transition class already selected.");
        var job=new MediaColdTransition{TenantId=tenant,AssetId=source.AssetId,ReplicaId=replica,Kind=kind,
            LocationCode=source.LocationCode,StorageClass=input.StorageClass,ObjectCount=source.ObjectCount,CreatedUtc=DateTimeOffset.UtcNow,CreatedBy=actor};
        db.ColdTransitions.Add(job); await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
        return Results.Accepted(value:job);
    }
    private static async Task<IResult> Recheck(Guid tenant,Guid id,RetryRequest input,MediaAssetDbContext db,TenantAccess access,
        ClaimsPrincipal user,IConfiguration config,CancellationToken ct)
    {
        if(!await Allowed(access,user,tenant,ct)) return Results.NotFound();
        if(!config.GetValue<bool>("MediaMaintenance:ColdTransitionObservationEnabled")) return Results.StatusCode(503);
        var row=await db.ColdTransitions.SingleOrDefaultAsync(x=>x.TenantId==tenant && x.Id==id,ct);
        if(row is null) return Results.NotFound();
        if(!string.Equals(row.Status, "Tagged", StringComparison.Ordinal) || row.LeaseId!=null || input.RowVersion is null ||
            !row.RowVersion.SequenceEqual(input.RowVersion)) return Results.Conflict();
        row.NextObservationUtc=DateTimeOffset.UtcNow;
        try { await db.SaveChangesAsync(ct); } catch(DbUpdateConcurrencyException) { return Results.Conflict(); }
        return Results.Accepted(value:row);
    }
    public sealed record RetryRequest(byte[] RowVersion);
    private static async Task<IResult> Retry(Guid tenant,Guid id,RetryRequest input,MediaAssetDbContext db,TenantAccess access,
        ClaimsPrincipal user,IConfiguration config,CancellationToken ct)
    {
        if(!await Allowed(access,user,tenant,ct)) return Results.NotFound();
        if(!config.GetValue<bool>("MediaMaintenance:ColdTransitionEnabled")) return Results.StatusCode(503);
        var row=await db.ColdTransitions.SingleOrDefaultAsync(x=>x.TenantId==tenant && x.Id==id,ct);
        if(row is null) return Results.NotFound();
        if(!string.Equals(row.Status, "Failed", StringComparison.Ordinal) || row.LeaseId!=null || input.RowVersion is null || !row.RowVersion.SequenceEqual(input.RowVersion)) return Results.Conflict();
        row.Status="Queued"; row.Attempts=0; row.Error=null;
        try { await db.SaveChangesAsync(ct); } catch(DbUpdateConcurrencyException) { return Results.Conflict(); }
        return Results.Accepted(value:row);
    }
}
