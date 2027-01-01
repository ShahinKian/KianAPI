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
        g.MapGet("/archives",Archives);
        g.MapPost("/variants/{variant:guid}",Queue);
        g.MapPost("/{id:guid}/retry",Retry);
    }
    private static Task<bool> Allowed(TenantAccess access,ClaimsPrincipal user,Guid tenant,CancellationToken ct)=>
        access.Companies(user).AnyAsync(x=>x.PublicId==tenant,ct);
    public sealed record Request(string DestinationCode,string Purpose="Replica",Guid? ArchiveSourceReplicaId=null);
    private static async Task<IResult> Queue(Guid tenant,Guid variant,Request input,MediaAssetDbContext db,
        MediaStorageRouter router,MediaStorageQuota quota,LibraryDbContext library,TenantAccess access,ClaimsPrincipal user,IConfiguration config,CancellationToken ct)
    {
        if(!await Allowed(access,user,tenant,ct)) return Results.NotFound();
        if(string.IsNullOrWhiteSpace(input.DestinationCode) || !router.Contains(input.DestinationCode)) return Results.BadRequest();
        if(input.Purpose is not ("Replica" or "Archive" or "Restore") ||
            (string.Equals(input.Purpose, "Restore", StringComparison.Ordinal))!=input.ArchiveSourceReplicaId.HasValue) return Results.BadRequest();
        var limit=await quota.LimitAsync(tenant,ct);
        await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
        var row=await db.Variants.SingleOrDefaultAsync(x=>x.TenantId==tenant && x.Id==variant && x.Format=="HLS" && (x.IsActive || input.Purpose!="Replica"),ct);
        if(row is null) return Results.NotFound();
        if(row.SizeBytes<=0 || string.Equals(row.StorageLocationCode, input.DestinationCode, StringComparison.Ordinal) ||
            !string.Equals(row.ObjectPrefix, $"tenants/{tenant:D}/assets/{row.AssetId:D}/hls/{row.Id:D}/", StringComparison.Ordinal) ||
            !await db.Assets.AnyAsync(x=>x.TenantId==tenant && x.Id==row.AssetId && x.Status=="Ready",ct))
            return Results.Conflict();
        if(await db.VariantDisposals.AnyAsync(x=>x.TenantId==tenant && x.VariantId==variant && x.Status=="Held",ct))
            return Results.Conflict("Variant is held for disposal.");
        if(await db.VariantRelocations.AnyAsync(x=>x.TenantId==tenant && x.VariantId==variant && x.Status!="Released",ct)) return Results.Conflict("Relocation pending.");
        var target=await db.StorageLocations.AsNoTracking().SingleOrDefaultAsync(x=>x.Code==input.DestinationCode && x.Enabled,ct);
        if(target is null || target.IsArchive!=(string.Equals(input.Purpose, "Archive", StringComparison.Ordinal))) return Results.Conflict("Invalid destination storage class.");
        var (sourceCode,sourceError)=await ResolveSourceAsync(db,router,library,config,tenant,variant,input,row,ct);
        if(sourceError is not null)return sourceError;
        if(!await StorageRegionPolicy.AllowsAsync(db,tenant,sourceCode!,ct))return Results.Conflict("Storage country not permitted.");
        if(string.Equals(sourceCode, input.DestinationCode, StringComparison.Ordinal)) return Results.Conflict();
        var existing=await db.VariantReplicas.SingleOrDefaultAsync(x=>x.TenantId==tenant && x.VariantId==variant && x.DestinationCode==input.DestinationCode,ct);
        if(existing is not null) return string.Equals(existing.Purpose, input.Purpose, StringComparison.Ordinal) && existing.ArchiveSourceReplicaId==input.ArchiveSourceReplicaId ? Results.Ok(existing) : Results.Conflict("Destination already reserved.");
        if(!await quota.CanReserveAsync(db,tenant,row.SizeBytes,limit,ct) ||
            !await StorageRegionPolicy.AllowsAsync(db,tenant,input.DestinationCode,ct) ||
            !await StorageAdmission.FitsAsync(db,input.DestinationCode,row.SizeBytes,ct)) return Results.Conflict("Insufficient capacity.");
        var copy=new MediaVariantReplica { TenantId=tenant,AssetId=row.AssetId,VariantId=row.Id,
            SourceCode=sourceCode!,DestinationCode=input.DestinationCode,Purpose=input.Purpose,ArchiveSourceReplicaId=input.ArchiveSourceReplicaId,SizeBytes=row.SizeBytes,CreatedUtc=DateTimeOffset.UtcNow };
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
    private static async Task<IResult> Archives(Guid tenant,MediaAssetDbContext db,TenantAccess access,ClaimsPrincipal user,
        CancellationToken ct,int page=1,int size=25)
    {
        if(!await Allowed(access,user,tenant,ct)) return Results.NotFound();
        if(page is <1 or >100000 || size is <1 or >100) return Results.BadRequest();
        return Results.Ok(await db.VariantReplicas.AsNoTracking().Where(x=>x.TenantId==tenant && x.Purpose=="Archive")
            .OrderByDescending(x=>x.CreatedUtc).ThenBy(x=>x.Id).Skip((page-1)*size).Take(size)
            .Select(x=>new { x.Id,x.AssetId,x.VariantId,x.DestinationCode,x.SizeBytes,x.Status,x.VerifiedUtc,x.ObjectCount,
                held=db.ReplicaDisposals.Any(d=>d.TenantId==tenant && d.Kind=="HLS" && d.ReplicaId==x.Id && d.Status=="Held") }).ToListAsync(ct));
    }
    public sealed record RetryRequest(byte[] RowVersion);
    private static async Task<IResult> Retry(Guid tenant,Guid id,RetryRequest input,MediaAssetDbContext db,TenantAccess access,ClaimsPrincipal user,CancellationToken ct)
    {
        if(!await Allowed(access,user,tenant,ct)) return Results.NotFound();
        var row=await db.VariantReplicas.SingleOrDefaultAsync(x=>x.TenantId==tenant && x.Id==id,ct);
        if(row is null) return Results.NotFound();
        if(!string.Equals(row.Status, "Failed", StringComparison.Ordinal) || row.LeaseId!=null || await db.ReplicaDisposals.AnyAsync(x=>x.TenantId==tenant && x.Kind=="HLS" && x.ReplicaId==id && x.Status=="Held",ct) || input.RowVersion is null || !row.RowVersion.SequenceEqual(input.RowVersion)) return Results.Conflict();
        if(string.Equals(row.Purpose, "Restore", StringComparison.Ordinal) && !await db.VariantReplicas.AnyAsync(x=>x.TenantId==tenant &&
            x.Id==row.ArchiveSourceReplicaId && x.Purpose=="Archive" && x.Status=="Verified" &&
            !db.ReplicaDisposals.Any(d=>d.TenantId==tenant && d.Kind=="HLS" && d.ReplicaId==x.Id && d.Status=="Held"),ct))
            return Results.Conflict("Archive is unavailable.");
        row.Status="Queued"; row.Attempts=0; row.Error=null;
        try { await db.SaveChangesAsync(ct); } catch(DbUpdateConcurrencyException) { return Results.Conflict(); }
        return Results.Accepted(value:row);
    }

    private static async Task<(string? Code,IResult? Error)> ResolveSourceAsync(MediaAssetDbContext db,MediaStorageRouter router,LibraryDbContext library,IConfiguration config,Guid tenant,Guid variant,Request input,MediaVariant row,CancellationToken ct)
    {
        var sourceCode=row.StorageLocationCode;
        if(string.Equals(input.Purpose, "Archive", StringComparison.Ordinal) && !await ArchiveEligibleAsync(db,library,tenant,row.AssetId,ct))return (null,Results.Conflict("Archive eligibility failed."));
        if(string.Equals(input.Purpose, "Restore", StringComparison.Ordinal))
        {
            var (archiveCode,restoreError)=await ResolveRestoreSourceAsync(db,router,config,tenant,variant,input,row,ct);
            if(restoreError is not null)return (null,restoreError);
            sourceCode=archiveCode!;
        }
        return (sourceCode,null);
    }

    private static async Task<bool> ArchiveEligibleAsync(MediaAssetDbContext db,LibraryDbContext library,Guid tenant,Guid assetId,CancellationToken ct)
    {
        var asset=await db.Assets.AsNoTracking().SingleAsync(x=>x.TenantId==tenant && x.Id==assetId,ct);
        var days=await db.RetentionPolicies.Where(x=>x.TenantId==tenant).Select(x=>(int?)x.ArchiveCandidateDays).SingleOrDefaultAsync(ct)??365;
        if(asset.CreatedUtc>DateTimeOffset.UtcNow.AddDays(-days) || asset.ReprocessRequested || asset.ProcessingLeaseId!=null ||
            !await library.Contents.AnyAsync(x=>x.TenantId==tenant && x.Id==asset.ContentId && x.Status=="Archived",ct) ||
            await library.PlaybackSessions.AnyAsync(x=>x.TenantId==tenant && x.AssetId==asset.Id && x.EndedUtc==null && x.ExpiresUtc>DateTimeOffset.UtcNow,ct))
            return false;
        return true;
    }

    private static async Task<(string? Code,IResult? Error)> ResolveRestoreSourceAsync(MediaAssetDbContext db,MediaStorageRouter router,IConfiguration config,Guid tenant,Guid variant,Request input,MediaVariant row,CancellationToken ct)
    {
        var archive=await db.VariantReplicas.AsNoTracking().SingleOrDefaultAsync(x=>x.TenantId==tenant && x.Id==input.ArchiveSourceReplicaId &&
            x.AssetId==row.AssetId && x.VariantId==variant && x.Purpose=="Archive" && x.Status=="Verified" && x.SizeBytes==row.SizeBytes,ct);
        if(archive is null || !router.Contains(archive.DestinationCode) ||
            await db.ReplicaDisposals.AnyAsync(x=>x.TenantId==tenant && x.Kind=="HLS" && x.ReplicaId==archive.Id && x.Status=="Held",ct))
            return (null,Results.Conflict("Verified archive required."));
        if(config.GetValue<bool>($"Storage:Locations:{archive.DestinationCode}:ColdRestoreEnabled") &&
            (!config.GetValue<bool>("MediaMaintenance:HlsColdRestoreEnabled") ||
            !await db.HlsColdRestores.AnyAsync(x=>x.TenantId==tenant && x.ReplicaId==archive.Id && x.VariantId==variant &&
                x.Status=="Available" && x.ReadyObjects==x.ObjectCount && x.AvailableUntilUtc>DateTimeOffset.UtcNow.AddHours(5),ct)))
            return (null,Results.Conflict("Cold HLS archive requires an available restore window."));
        if(await db.ColdTransitions.AnyAsync(x=>x.TenantId==tenant && x.Kind=="HLS" && x.ReplicaId==archive.Id && (x.Status=="Queued" || x.Status=="Tagging"),ct)) return (null,Results.Conflict("Cold transition pending."));
        return (archive.DestinationCode,null);
    }
}
