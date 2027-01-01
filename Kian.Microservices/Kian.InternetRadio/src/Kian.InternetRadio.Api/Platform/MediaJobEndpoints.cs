using System.Security.Claims;
using System.Text.Json;
using Kian.InternetRadio.Api.Tenancy;
using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Api.Platform;

public static class MediaJobEndpoints
{
    public static void Map(WebApplication app)
    {
        var group=app.MapGroup("/api/v1/tenants/{tenant:guid}/media-jobs")
            .RequireAuthorization().RequireRateLimiting("tenant-api");
        group.MapGet("/",List);
        group.MapGet("/storage-usage",Usage);
        group.MapPost("/{asset:guid}/retry",Retry);
        group.MapPost("/{asset:guid}/reprocess",Reprocess);
        group.MapGet("/{asset:guid}/versions",Versions);
    }

    private static Task<bool> Allowed(TenantPermissionService permissions,ClaimsPrincipal user,Guid tenant,CancellationToken ct) =>
        permissions.AllowsAsync(user,tenant,TenantPermissions.MediaUpload,null,ct);

    private static async Task<IResult> List(Guid tenant,MediaAssetDbContext db,TenantPermissionService permissions,
        ClaimsPrincipal user,CancellationToken ct,string? status=null,int page=1,int size=25)
    {
        if (!await Allowed(permissions,user,tenant,ct)) return Results.NotFound();
        if (page is < 1 or > 100000 || size is < 1 or > 100 ||
            status is not (null or "Pending" or "Uploaded" or "Ready" or "Failed" or "Rejected"))
            return Results.BadRequest();
        var query=db.Assets.AsNoTracking().Where(x=>x.TenantId==tenant);
        if (status is not null) query=query.Where(x=>x.Status==status);
        return Results.Ok(await query.OrderByDescending(x=>x.CreatedUtc).ThenBy(x=>x.Id)
            .Skip((page-1)*size).Take(size).Select(x=>new { x.Id,x.ContentId,x.Name,x.Status,x.SizeBytes,
                x.ReprocessRequested,x.RequestedMaxHeight,x.ProcessingAttempts,x.ProcessingError,x.ProcessingLeaseUntilUtc,x.CreatedUtc,x.RowVersion }).ToListAsync(ct));
    }

    private static async Task<IResult> Usage(Guid tenant,MediaAssetDbContext db,
        Kian.InternetRadio.Api.Platform.Infrastructure.MediaStorageQuota quota,TenantPermissionService permissions,
        ClaimsPrincipal user,CancellationToken ct)
    {
        if (!await Allowed(permissions,user,tenant,ct)) return Results.NotFound();
        return Results.Ok(await quota.UsageAsync(db,tenant,await quota.LimitAsync(tenant,ct),ct));
    }

    public sealed record ReprocessRequest(int? MaxHeight,byte[] RowVersion);
    private static async Task<IResult> Reprocess(Guid tenant,Guid asset,ReprocessRequest input,MediaAssetDbContext db,
        LibraryDbContext library,TenantPermissionService permissions,ClaimsPrincipal user,CancellationToken ct)
    {
        if(!await Allowed(permissions,user,tenant,ct)) return Results.NotFound();
        if(input.RowVersion is null || input.MaxHeight is not (null or 360 or 480 or 720 or 1080)) return Results.BadRequest();
        await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
        var row=await db.Assets.SingleOrDefaultAsync(x=>x.TenantId==tenant && x.Id==asset,ct);
        if(row is null) return Results.NotFound();
        if(!string.Equals(row.Status, "Ready", StringComparison.Ordinal) || row.ReprocessRequested || row.ProcessingLeaseId!=null ||
            !row.RowVersion.SequenceEqual(input.RowVersion) ||
            !(row.ContentType.StartsWith("audio/",StringComparison.Ordinal) || row.ContentType.StartsWith("video/",StringComparison.Ordinal))) return Results.Conflict();
        if(!await library.Contents.AnyAsync(x=>x.TenantId==tenant && x.Id==row.ContentId && x.Status!="Archived",ct))
            return Results.Conflict();
        if(await db.Relocations.AnyAsync(x=>x.TenantId==tenant && x.AssetId==asset && x.Status=="PendingVerification",ct))
            return Results.Conflict("Relocation is pending.");
        row.ReprocessRequested=true; row.RequestedMaxHeight=input.MaxHeight;
        row.ProcessingAttempts=0; row.ProcessingError=null;
        var now=DateTimeOffset.UtcNow;
        db.Outbox.Add(new MediaOutbox { TenantId=tenant,Type="media.uploaded",CreatedUtc=now,NextAttemptUtc=now,
            Payload=JsonSerializer.Serialize(new { assetId=asset,contentId=row.ContentId }) });
        await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
        return Results.Accepted(value:new { assetId=asset,row.ReprocessRequested,row.RowVersion });
    }

    private static async Task<IResult> Versions(Guid tenant,Guid asset,MediaAssetDbContext db,
        TenantPermissionService permissions,ClaimsPrincipal user,CancellationToken ct,int page=1,int size=25)
    {
        if(!await Allowed(permissions,user,tenant,ct)) return Results.NotFound();
        if(page is <1 or >100000 || size is <1 or >100) return Results.BadRequest();
        return Results.Ok(await db.Variants.AsNoTracking().Where(x=>x.TenantId==tenant && x.AssetId==asset)
            .OrderByDescending(x=>x.CreatedUtc).ThenBy(x=>x.Id).Skip((page-1)*size).Take(size)
            .Select(x=>new { x.Id,x.Format,x.IsActive,x.Height,x.SizeBytes,x.CreatedUtc,x.RetiredUtc,x.WatermarkRevision }).ToListAsync(ct));
    }

    public sealed record RetryRequest(byte[] RowVersion);
    private static async Task<IResult> Retry(Guid tenant,Guid asset,RetryRequest input,MediaAssetDbContext db,
        LibraryDbContext library,TenantPermissionService permissions,ClaimsPrincipal user,CancellationToken ct)
    {
        if (!await Allowed(permissions,user,tenant,ct)) return Results.NotFound();
        if (input.RowVersion is null) return Results.BadRequest();
        await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
        var row=await db.Assets.SingleOrDefaultAsync(x=>x.TenantId==tenant && x.Id==asset,ct);
        if (row is null) return Results.NotFound();
        if (!string.Equals(row.Status, "Failed", StringComparison.Ordinal) || row.ProcessingLeaseId!=null || !row.RowVersion.SequenceEqual(input.RowVersion))
            return Results.Conflict();
        if (!await library.Contents.AnyAsync(x=>x.TenantId==tenant && x.Id==row.ContentId && x.Status!="Archived",ct))
            return Results.Conflict();
        row.Status="Uploaded"; row.ProcessingAttempts=0; row.ProcessingError=null; row.ProcessingLeaseUntilUtc=null;
        var now=DateTimeOffset.UtcNow;
        db.Outbox.Add(new MediaOutbox { TenantId=tenant,Type="media.uploaded",CreatedUtc=now,NextAttemptUtc=now,
            Payload=JsonSerializer.Serialize(new { assetId=asset,contentId=row.ContentId }) });
        try { await db.SaveChangesAsync(ct); await tx.CommitAsync(ct); }
        catch (DbUpdateConcurrencyException) { return Results.Conflict(); }
        return Results.Accepted(value:new { assetId=asset,row.Status,row.RowVersion });
    }
}
