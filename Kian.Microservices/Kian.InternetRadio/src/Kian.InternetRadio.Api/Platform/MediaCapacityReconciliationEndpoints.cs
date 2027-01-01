using System.Security.Claims;
using Amazon.S3;
using Amazon.S3.Model;
using Kian.InternetRadio.Api.Platform.Infrastructure;
using Kian.InternetRadio.Api.Tenancy;
using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Api.Platform;

public static class MediaCapacityReconciliationEndpoints
{
    public static void Map(WebApplication app)
    {
        app.MapPost("/api/v1/tenants/{tenant:guid}/media-inventory/assets/{asset:guid}/reconcile-deletion",Reconcile)
            .RequireAuthorization("PlatformAdmin").RequireRateLimiting("tenant-api");
    }

    public sealed record Request(byte[] RowVersion);

    private static async Task<IResult> Reconcile(Guid tenant,Guid asset,Request input,MediaAssetDbContext db,
        LibraryDbContext library,MediaStorageRouter router,MediaReferenceCheck references,
        TenantAccess access,ClaimsPrincipal user,IConfiguration config,CancellationToken ct)
    {
        if (!await access.Companies(user).AnyAsync(x=>x.PublicId==tenant,ct)) return Results.NotFound();
        if (!config.GetValue<bool>("MediaMaintenance:ReconciliationEnabled")) return Results.StatusCode(503);
        if (input.RowVersion is null) return Results.BadRequest();
        await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
        var row=await db.Assets.SingleOrDefaultAsync(x=>x.TenantId==tenant && x.Id==asset,ct);
        if (row is null) return Results.NotFound();
        if (!string.Equals(row.Status, "Rejected", StringComparison.Ordinal) || row.ProcessingLeaseId!=null || !row.RowVersion.SequenceEqual(input.RowVersion) ||
            row.CreatedUtc>DateTimeOffset.UtcNow.AddDays(-7)) return Results.Conflict("Only old rejected assets are eligible.");
        if (await db.MultipartUploads.AnyAsync(x=>x.TenantId==tenant && x.AssetId==asset,ct) ||
            await db.Covers.AnyAsync(x=>x.TenantId==tenant && x.AssetId==asset,ct) ||
            await db.WatermarkPolicies.AnyAsync(x=>x.TenantId==tenant && x.LogoAssetId==asset,ct) ||
            await db.Relocations.AnyAsync(x=>x.TenantId==tenant && x.AssetId==asset && x.Status!="Released",ct) ||
            await db.Replicas.AnyAsync(x=>x.TenantId==tenant && x.AssetId==asset,ct) ||
            await db.Captions.AnyAsync(x=>x.TenantId==tenant && x.AssetId==asset,ct) ||
            await db.Variants.AnyAsync(x=>x.TenantId==tenant && x.AssetId==asset,ct)) return Results.Conflict("Asset has dependencies.");
        if (await library.Contents.AnyAsync(x=>x.TenantId==tenant && x.Id==row.ContentId && x.Status!="Draft" && x.Status!="Archived",ct))
            return Results.Conflict("Content is active.");
        var prefix=$"tenants/{tenant:D}/assets/{asset:D}/";
        if (!await references.IsUnreferencedAsync(tenant,asset,prefix+"original",ct)) return Results.Conflict("Reference exists or cannot be verified.");
        // Check the entire asset prefix, including orphan derivatives.
        var (storage,options)=router.Resolve(row.StorageLocationCode);
        var objects=await storage.ListObjectsV2Async(new ListObjectsV2Request
        { BucketName=options.Bucket,Prefix=prefix,MaxKeys=1 },ct);
        if (objects.IsTruncated==true || (objects.S3Objects?.Count??0)>0) return Results.Conflict("Storage objects still exist.");
        if(!await StorageDeletionGuard.IsSafeAsync(router.Resolve(row.StorageLocationCode),prefix,ct))
            return Results.Conflict("Storage versioning or unfinished uploads prevent release.");
        // Retain a tombstone; never reuse an asset identifier.
        row.Status="Deleted"; row.ReservedDerivativeBytes=0;
        await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
        return Results.NoContent();
    }
}
