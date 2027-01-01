using System.Security.Claims;
using Amazon.S3.Model;
using Kian.InternetRadio.Api.Platform.Infrastructure;
using Kian.InternetRadio.Api.Tenancy;
using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Api.Platform;

public static class MediaVariantDisposalEndpoints
{
    public static void Map(WebApplication app)
    {
        var g=app.MapGroup("/api/v1/tenants/{tenant:guid}/media-variant-disposal")
            .RequireAuthorization("PlatformAdmin").RequireRateLimiting("tenant-api");
        g.MapGet("/",List);
        g.MapPost("/variants/{variant:guid}",Hold);
        g.MapPost("/{id:guid}/release",Release);
        g.MapPost("/{id:guid}/confirm-absence",Confirm);
        g.MapPost("/{id:guid}/delete-objects",DeleteObjects);
    }
    private static Task<bool> Allowed(TenantAccess access,ClaimsPrincipal user,Guid tenant,CancellationToken ct)=>
        access.Companies(user).AnyAsync(x=>x.PublicId==tenant,ct);
    private static long Actor(ClaimsPrincipal user)=>long.TryParse(user.FindFirst(ClaimTypes.NameIdentifier)?.Value, System.Globalization.CultureInfo.InvariantCulture,out var id)?id:0;
    private static async Task<IResult> List(Guid tenant,MediaAssetDbContext db,TenantAccess access,ClaimsPrincipal user,
        CancellationToken ct,int page=1,int size=25)
    {
        if(!await Allowed(access,user,tenant,ct)) return Results.NotFound();
        if(page is <1 or >100000 || size is <1 or >100) return Results.BadRequest();
        return Results.Ok(await db.VariantDisposals.AsNoTracking().Where(x=>x.TenantId==tenant)
            .OrderByDescending(x=>x.CreatedUtc).ThenBy(x=>x.Id).Skip((page-1)*size).Take(size).ToListAsync(ct));
    }
    private static async Task<bool> Eligible(MediaAssetDbContext db,LibraryDbContext library,MediaVariant row,CancellationToken ct)
    {
        var now=DateTimeOffset.UtcNow;
        var days=await db.RetentionPolicies.Where(x=>x.TenantId==row.TenantId).Select(x=>(int?)x.RetiredVariantDays).SingleOrDefaultAsync(ct)??30;
        if(row.IsActive || row.RetiredUtc is null || row.RetiredUtc>now.AddDays(-days) ||
            !string.Equals(row.Format, "HLS", StringComparison.Ordinal) || row.SizeBytes<=0 ||
            !string.Equals(row.ObjectPrefix, $"tenants/{row.TenantId:D}/assets/{row.AssetId:D}/hls/{row.Id:D}/", StringComparison.Ordinal)) return false;
        if(!await db.Variants.AnyAsync(x=>x.TenantId==row.TenantId && x.AssetId==row.AssetId && x.Format=="HLS" && x.IsActive,ct) ||
            await db.VariantRelocations.AnyAsync(x=>x.TenantId==row.TenantId && x.VariantId==row.Id && x.Status!="Released",ct) ||
            await db.VariantReplicas.AnyAsync(x=>x.TenantId==row.TenantId && x.VariantId==row.Id,ct) ||
            !await db.Assets.AnyAsync(x=>x.TenantId==row.TenantId && x.Id==row.AssetId && x.Status=="Ready" &&
                !x.ReprocessRequested && x.ProcessingLeaseId==null,ct)) return false;
        return !await library.PlaybackSessions.AnyAsync(x=>x.TenantId==row.TenantId && x.AssetId==row.AssetId &&
            x.EndedUtc==null && x.ExpiresUtc>now,ct);
    }
    private static async Task<IResult> Hold(Guid tenant,Guid variant,MediaAssetDbContext db,LibraryDbContext library,
        TenantAccess access,ClaimsPrincipal user,CancellationToken ct)
    {
        if(!await Allowed(access,user,tenant,ct)) return Results.NotFound();
        await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
        var row=await db.Variants.SingleOrDefaultAsync(x=>x.TenantId==tenant && x.Id==variant,ct);
        if(row is null) return Results.NotFound();
        if(!await Eligible(db,library,row,ct) || await db.VariantDisposals.AnyAsync(x=>x.TenantId==tenant &&
            x.VariantId==variant && x.Status=="Held",ct)) return Results.Conflict();
        var now=DateTimeOffset.UtcNow;
        var hold=new MediaVariantDisposal { TenantId=tenant,AssetId=row.AssetId,VariantId=row.Id,
            LocationCode=row.StorageLocationCode,ObjectPrefix=row.ObjectPrefix,SizeBytes=row.SizeBytes,
            CreatedBy=Actor(user),CreatedUtc=now,EligibleUtc=now.AddDays(7) };
        db.VariantDisposals.Add(hold); await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
        return Results.Accepted(value:hold);
    }
    public sealed record Request(byte[] RowVersion);
    private static async Task<IResult> Release(Guid tenant,Guid id,Request input,MediaAssetDbContext db,
        TenantAccess access,ClaimsPrincipal user,CancellationToken ct)
    {
        if(!await Allowed(access,user,tenant,ct)) return Results.NotFound();
        var hold=await db.VariantDisposals.SingleOrDefaultAsync(x=>x.TenantId==tenant && x.Id==id,ct);
        if(hold is null) return Results.NotFound();
        if(!string.Equals(hold.Status, "Held", StringComparison.Ordinal) || hold.DeletionStarted || input.RowVersion is null || !hold.RowVersion.SequenceEqual(input.RowVersion)) return Results.Conflict();
        hold.Status="Released"; hold.ResolvedUtc=DateTimeOffset.UtcNow; hold.ResolvedBy=Actor(user);
        try { await db.SaveChangesAsync(ct); } catch(DbUpdateConcurrencyException) { return Results.Conflict(); }
        return Results.NoContent();
    }
    private static async Task<IResult> DeleteObjects(Guid tenant,Guid id,Request input,MediaAssetDbContext db,LibraryDbContext library,
        MediaStorageRouter router,TenantAccess access,ClaimsPrincipal user,IConfiguration config,CancellationToken ct)
    {
        if(!await Allowed(access,user,tenant,ct)) return Results.NotFound();
        return await DeleteBatchAsync(tenant,id,input,db,library,router,config,false,ct);
    }
    internal static async Task<IResult> DeleteBatchAsync(Guid tenant,Guid id,Request input,MediaAssetDbContext db,
        LibraryDbContext library,MediaStorageRouter router,IConfiguration config,bool workerOnly,CancellationToken ct)
    {
        if(!config.GetValue<bool>("MediaMaintenance:ReconciliationEnabled") ||
            !config.GetValue<bool>("MediaMaintenance:RetiredVariantDeletionEnabled")) return Results.StatusCode(503);
        await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
        var hold=await db.VariantDisposals.SingleOrDefaultAsync(x=>x.TenantId==tenant && x.Id==id,ct);
        if(hold is null) return Results.NotFound();
        if(!string.Equals(hold.Status, "Held", StringComparison.Ordinal) || (workerOnly && !hold.DeletionStarted) || hold.EligibleUtc>DateTimeOffset.UtcNow || input.RowVersion is null ||
            !hold.RowVersion.SequenceEqual(input.RowVersion)) return Results.Conflict();
        var row=await db.Variants.SingleOrDefaultAsync(x=>x.TenantId==tenant && x.Id==hold.VariantId && x.AssetId==hold.AssetId,ct);
        if(row is null || !string.Equals(row.ObjectPrefix, hold.ObjectPrefix, StringComparison.Ordinal) || !string.Equals(row.StorageLocationCode, hold.LocationCode, StringComparison.Ordinal) ||
            row.SizeBytes!=hold.SizeBytes || !await Eligible(db,library,row,ct)) return Results.Conflict();
        var target=router.Resolve(hold.LocationCode);
        if(!await StorageDeletionGuard.IsSafeAsync(target,hold.ObjectPrefix,ct)) return Results.Conflict("Versioned storage or incomplete multipart upload.");
        // Limit each call to a small batch. Keep the durable hold and full accounting
        // until a separate confirm-absence call succeeds.
        var page=await target.Client.ListObjectsV2Async(new ListObjectsV2Request
            { BucketName=target.Options.Bucket,Prefix=hold.ObjectPrefix,MaxKeys=100 },ct);
        var objects=page.S3Objects??[];
        foreach(var key in objects.Select(item=>item.Key))
        {
            if(!key.StartsWith(hold.ObjectPrefix,StringComparison.Ordinal) ||
                !System.Text.RegularExpressions.Regex.IsMatch(key[hold.ObjectPrefix.Length..],
                    @"^(master\.m3u8|((v[0-9]{1,4}|[as][0-7])/)?(index\.m3u8|seg[0-9]{6}\.(ts|vtt)))$", System.Text.RegularExpressions.RegexOptions.ExplicitCapture, TimeSpan.FromSeconds(1)))
                return Results.Conflict("Unexpected object; manual review required.");
        }
        // Persist irreversible intent before issuing any destructive storage call.
        if(!hold.DeletionStarted)
        {
            hold.DeletionStarted=true;
            await db.SaveChangesAsync(ct);
        }
        await tx.CommitAsync(ct);
        foreach(var item in objects)
            await target.Client.DeleteObjectAsync(new DeleteObjectRequest
                { BucketName=target.Options.Bucket,Key=item.Key },ct);
        return Results.Ok(new { processed=objects.Count,requiresAbsenceConfirmation=true,rowVersion=hold.RowVersion });
    }
    private static async Task<IResult> Confirm(Guid tenant,Guid id,Request input,MediaAssetDbContext db,LibraryDbContext library,
        MediaStorageRouter router,TenantAccess access,ClaimsPrincipal user,IConfiguration config,CancellationToken ct)
    {
        if(!await Allowed(access,user,tenant,ct)) return Results.NotFound();
        if(!config.GetValue<bool>("MediaMaintenance:ReconciliationEnabled")) return Results.StatusCode(503);
        await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
        var hold=await db.VariantDisposals.SingleOrDefaultAsync(x=>x.TenantId==tenant && x.Id==id,ct);
        if(hold is null) return Results.NotFound();
        if(!string.Equals(hold.Status, "Held", StringComparison.Ordinal) || hold.EligibleUtc>DateTimeOffset.UtcNow || input.RowVersion is null ||
            !hold.RowVersion.SequenceEqual(input.RowVersion)) return Results.Conflict();
        var row=await db.Variants.SingleOrDefaultAsync(x=>x.TenantId==tenant && x.Id==hold.VariantId && x.AssetId==hold.AssetId,ct);
        if(row is null || !string.Equals(row.ObjectPrefix, hold.ObjectPrefix, StringComparison.Ordinal) || !string.Equals(row.StorageLocationCode, hold.LocationCode, StringComparison.Ordinal) ||
            row.SizeBytes!=hold.SizeBytes || !await Eligible(db,library,row,ct)) return Results.Conflict();
        var target=router.Resolve(hold.LocationCode);
        if(!await StorageDeletionGuard.IsSafeAsync(target,hold.ObjectPrefix,ct)) return Results.Conflict("Versioned storage or incomplete multipart upload.");
        var objects=await target.Client.ListObjectsV2Async(new ListObjectsV2Request
            { BucketName=target.Options.Bucket,Prefix=hold.ObjectPrefix,MaxKeys=1 },ct);
        if(objects.IsTruncated==true || (objects.S3Objects?.Count??0)>0) return Results.Conflict("Objects still exist.");
        db.Variants.Remove(row);
        hold.Status="Deleted"; hold.ResolvedUtc=DateTimeOffset.UtcNow; hold.ResolvedBy=Actor(user);
        await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
        return Results.NoContent();
    }
}
