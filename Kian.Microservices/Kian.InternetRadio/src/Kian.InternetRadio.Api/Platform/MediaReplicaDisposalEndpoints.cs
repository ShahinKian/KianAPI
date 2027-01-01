using System.Security.Claims;
using Kian.InternetRadio.Api.Platform.Infrastructure;
using Kian.InternetRadio.Api.Tenancy;
using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Api.Platform;

public static partial class MediaReplicaDisposalEndpoints
{
    public static void Map(WebApplication app)
    {
        var g=app.MapGroup("/api/v1/tenants/{tenant:guid}/media-replica-disposal")
            .RequireAuthorization("PlatformAdmin").RequireRateLimiting("tenant-api");
        g.MapGet("/",List);
        g.MapPost("/{kind}/{replica:guid}/hold",Hold);
        g.MapPost("/{id:guid}/release",Release);
        g.MapPost("/{id:guid}/delete-objects",DeleteObjects);
        g.MapPost("/{id:guid}/confirm-absence",Confirm);
    }
    private static Task<bool> Allowed(TenantAccess access,ClaimsPrincipal user,Guid tenant,CancellationToken ct)=>
        access.Companies(user).AnyAsync(x=>x.PublicId==tenant,ct);
    private static long Actor(ClaimsPrincipal user)=>long.TryParse(user.FindFirst(ClaimTypes.NameIdentifier)?.Value, System.Globalization.CultureInfo.InvariantCulture,out var id)?id:0;
    private static async Task<IResult> List(Guid tenant,MediaAssetDbContext db,TenantAccess access,ClaimsPrincipal user,
        CancellationToken ct,int page=1,int size=25)
    {
        if(!await Allowed(access,user,tenant,ct)) return Results.NotFound();
        if(page is <1 or >100000 || size is <1 or >100) return Results.BadRequest();
        return Results.Ok(await db.ReplicaDisposals.AsNoTracking().Where(x=>x.TenantId==tenant)
            .OrderByDescending(x=>x.CreatedUtc).ThenBy(x=>x.Id).Skip((page-1)*size).Take(size).ToListAsync(ct));
    }
    private static async Task<IResult> Hold(Guid tenant,string kind,Guid replica,MediaAssetDbContext db,LibraryDbContext library,
        TenantAccess access,ClaimsPrincipal user,CancellationToken ct)
    {
        if(!await Allowed(access,user,tenant,ct)) return Results.NotFound();
        if(kind is not ("Original" or "HLS")) return Results.BadRequest();
        await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
        if(await db.ReplicaDisposals.AnyAsync(x=>x.TenantId==tenant && x.Kind==kind && x.ReplicaId==replica && x.Status=="Held",ct))
            return Results.Conflict();
        var now=DateTimeOffset.UtcNow;
        var hold=new MediaReplicaDisposal { TenantId=tenant,Kind=kind,ReplicaId=replica,CreatedUtc=now,EligibleUtc=now.AddDays(7),CreatedBy=Actor(user) };
        if(string.Equals(kind, "Original", StringComparison.Ordinal))
        {
            var copy=await db.Replicas.SingleOrDefaultAsync(x=>x.TenantId==tenant && x.Id==replica,ct);
            if(copy is null) return Results.NotFound();
            if(copy.Status is not ("Verified" or "Failed") || copy.LeaseId!=null) return Results.Conflict("Copy is active.");
            hold.AssetId=copy.AssetId; hold.LocationCode=copy.DestinationCode;
            hold.ObjectPrefix=MediaReplicaWorker.Key(copy); hold.SizeBytes=copy.SizeBytes;
        }
        else
        {
            var copy=await db.VariantReplicas.SingleOrDefaultAsync(x=>x.TenantId==tenant && x.Id==replica,ct);
            if(copy is null) return Results.NotFound();
            if(copy.Status is not ("Verified" or "Failed") || copy.LeaseId!=null) return Results.Conflict("Copy is active.");
            hold.AssetId=copy.AssetId; hold.LocationCode=copy.DestinationCode;
            hold.ObjectPrefix=HlsReplicaWorker.Prefix(copy); hold.SizeBytes=copy.SizeBytes;
        }
        if(!await EligibleAsync(db,library,hold,ct)) return Results.Conflict("Primary media or active dependencies prevent disposal.");
        db.ReplicaDisposals.Add(hold); await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
        return Results.Accepted(value:hold);
    }
    private static async Task<bool> EligibleAsync(MediaAssetDbContext db,LibraryDbContext library,MediaReplicaDisposal hold,CancellationToken ct)
    {
        if(await db.ColdTransitions.AnyAsync(x=>x.TenantId==hold.TenantId && x.Kind==hold.Kind && x.ReplicaId==hold.ReplicaId && (x.Status=="Queued" || x.Status=="Tagging"),ct)) return false;
        var asset=await db.Assets.AsNoTracking().SingleOrDefaultAsync(x=>x.TenantId==hold.TenantId && x.Id==hold.AssetId &&
            x.Status=="Ready" && !x.ReprocessRequested && x.ProcessingLeaseId==null,ct);
        if(asset is null || string.Equals(asset.StorageLocationCode, hold.LocationCode, StringComparison.Ordinal) ||
            await db.Relocations.AnyAsync(x=>x.TenantId==hold.TenantId && x.AssetId==hold.AssetId && x.Status!="Released",ct) ||
            await library.PlaybackSessions.AnyAsync(x=>x.TenantId==hold.TenantId && x.AssetId==hold.AssetId &&
                x.EndedUtc==null && x.ExpiresUtc>DateTimeOffset.UtcNow,ct)) return false;
        if(string.Equals(hold.Kind, "Original", StringComparison.Ordinal))
        {
            if(await (from restore in db.ColdRestores join dependent in db.Replicas on restore.Id equals dependent.ColdRestoreId
                where restore.TenantId==hold.TenantId && restore.ReplicaId==hold.ReplicaId && dependent.TenantId==hold.TenantId &&
                    (dependent.Status=="Queued" || dependent.Status=="Copying") select dependent.Id).AnyAsync(ct)) return false;
            if(await db.ColdRestores.AnyAsync(x=>x.TenantId==hold.TenantId && x.ReplicaId==hold.ReplicaId && (x.Status=="Queued" || x.Status=="Restoring" || (x.Status=="Available" && x.AvailableUntilUtc>DateTimeOffset.UtcNow)),ct)) return false;
            var copy=await db.Replicas.AsNoTracking().SingleOrDefaultAsync(x=>x.TenantId==hold.TenantId && x.AssetId==hold.AssetId && x.Id==hold.ReplicaId,ct);
            return copy is not null && copy.LeaseId==null && copy.Status is ("Verified" or "Failed") &&
                string.Equals(copy.DestinationCode, hold.LocationCode, StringComparison.Ordinal) && copy.SizeBytes==hold.SizeBytes &&
                string.Equals(MediaReplicaWorker.Key(copy), hold.ObjectPrefix, StringComparison.Ordinal) && string.Equals(asset.Sha256, copy.Sha256, StringComparison.Ordinal) && asset.SizeBytes==copy.SizeBytes;
        }
        if(!string.Equals(hold.Kind, "HLS", StringComparison.Ordinal)) return false;
        var variantCopy=await db.VariantReplicas.AsNoTracking().SingleOrDefaultAsync(x=>x.TenantId==hold.TenantId &&
            x.AssetId==hold.AssetId && x.Id==hold.ReplicaId,ct);
        return variantCopy is not null && !await db.HlsColdRestores.AnyAsync(x=>x.TenantId==hold.TenantId && x.ReplicaId==hold.ReplicaId && (x.Status=="Queued" || x.Status=="Restoring" || (x.Status=="Available" && x.AvailableUntilUtc>DateTimeOffset.UtcNow)),ct) && !await db.VariantRelocations.AnyAsync(x=>x.TenantId==hold.TenantId && x.ReplicaId==hold.ReplicaId && x.Status!="Released",ct) && !await db.VariantReplicas.AnyAsync(x=>x.TenantId==hold.TenantId && x.ArchiveSourceReplicaId==hold.ReplicaId && (x.Status=="Queued" || x.Status=="Copying"),ct) && variantCopy.LeaseId==null && variantCopy.Status is ("Verified" or "Failed") &&
            string.Equals(variantCopy.DestinationCode, hold.LocationCode, StringComparison.Ordinal) && variantCopy.SizeBytes==hold.SizeBytes &&
            string.Equals(HlsReplicaWorker.Prefix(variantCopy), hold.ObjectPrefix, StringComparison.Ordinal) &&
            await db.Variants.AnyAsync(x=>x.TenantId==hold.TenantId && x.AssetId==hold.AssetId && x.Id==variantCopy.VariantId &&
                x.StorageLocationCode!=hold.LocationCode && x.SizeBytes==hold.SizeBytes,ct);
    }
    public sealed record Request(byte[] RowVersion);
    private static async Task<IResult> Release(Guid tenant,Guid id,Request input,MediaAssetDbContext db,
        TenantAccess access,ClaimsPrincipal user,CancellationToken ct)
    {
        if(!await Allowed(access,user,tenant,ct)) return Results.NotFound();
        var hold=await db.ReplicaDisposals.SingleOrDefaultAsync(x=>x.TenantId==tenant && x.Id==id,ct);
        if(hold is null) return Results.NotFound();
        if(!string.Equals(hold.Status, "Held", StringComparison.Ordinal) || hold.DeletionStarted || input.RowVersion is null || !hold.RowVersion.SequenceEqual(input.RowVersion)) return Results.Conflict();
        hold.Status="Released"; hold.ResolvedUtc=DateTimeOffset.UtcNow; hold.ResolvedBy=Actor(user);
        try { await db.SaveChangesAsync(ct); } catch(DbUpdateConcurrencyException) { return Results.Conflict(); }
        return Results.NoContent();
    }
}
