using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Api.Platform.Infrastructure;

public sealed record ColdTransitionSource(Guid AssetId,string LocationCode,string Prefix,long SizeBytes,int ObjectCount);
public static class ColdTransitionEligibility
{
    public static async Task<ColdTransitionSource?> FindAsync(MediaAssetDbContext db,LibraryDbContext library,
        IConfiguration config,Guid tenant,string kind,Guid replica,CancellationToken ct)
    {
        ColdTransitionSource source;
        if(string.Equals(kind, "Original", StringComparison.Ordinal))
        {
            var copy=await db.Replicas.AsNoTracking().SingleOrDefaultAsync(x=>x.TenantId==tenant && x.Id==replica &&
                x.Status=="Verified" && x.LeaseId==null && x.VerifiedUtc!=null,ct);
            if(copy is null || copy.SizeBytes<=0 || copy.Sha256 is not {Length:64}) return null;
            if(await db.ColdRestores.AnyAsync(x=>x.TenantId==tenant && x.ReplicaId==replica &&
                (x.Status=="Queued" || x.Status=="Restoring" || (x.Status=="Available" && x.AvailableUntilUtc>DateTimeOffset.UtcNow)),ct)) return null;
            source=new(copy.AssetId,copy.DestinationCode,MediaReplicaWorker.Key(copy),copy.SizeBytes,1);
        }
        else if(string.Equals(kind, "HLS", StringComparison.Ordinal))
        {
            var copy=await db.VariantReplicas.AsNoTracking().SingleOrDefaultAsync(x=>x.TenantId==tenant && x.Id==replica &&
                x.Purpose=="Archive" && x.Status=="Verified" && x.LeaseId==null && x.VerifiedUtc!=null,ct);
            if(copy is null || copy.SizeBytes<=0 || copy.ObjectCount is <1 or >10000) return null;
            if(await db.HlsColdRestores.AnyAsync(x=>x.TenantId==tenant && x.ReplicaId==replica &&
                (x.Status=="Queued" || x.Status=="Restoring" || (x.Status=="Available" && x.AvailableUntilUtc>DateTimeOffset.UtcNow)),ct) ||
                await db.VariantRelocations.AnyAsync(x=>x.TenantId==tenant && x.VariantId==copy.VariantId && x.Status!="Released",ct) ||
                await db.VariantReplicas.AnyAsync(x=>x.TenantId==tenant && x.ArchiveSourceReplicaId==replica && (x.Status=="Queued" || x.Status=="Copying"),ct)) return null;
            source=new(copy.AssetId,copy.DestinationCode,HlsReplicaWorker.Prefix(copy),copy.SizeBytes,copy.ObjectCount);
        }
        else return null;
        if(!config.GetValue<bool>($"Storage:Locations:{source.LocationCode}:ColdTransitionEnabled") ||
            !config.GetValue<bool>($"Storage:Locations:{source.LocationCode}:ColdRestoreEnabled") ||
            !await db.StorageLocations.AnyAsync(x=>x.Code==source.LocationCode && x.IsArchive && x.Enabled,ct) ||
            await db.ReplicaDisposals.AnyAsync(x=>x.TenantId==tenant && x.Kind==kind && x.ReplicaId==replica && x.Status=="Held",ct) ||
            await db.Relocations.AnyAsync(x=>x.TenantId==tenant && x.AssetId==source.AssetId && x.Status!="Released",ct)) return null;
        var asset=await db.Assets.AsNoTracking().SingleOrDefaultAsync(x=>x.TenantId==tenant && x.Id==source.AssetId &&
            x.Status=="Ready" && !x.ReprocessRequested && x.ProcessingLeaseId==null,ct);
        if(asset is null || string.Equals(asset.StorageLocationCode, source.LocationCode, StringComparison.Ordinal)) return null;
        var days=await db.RetentionPolicies.Where(x=>x.TenantId==tenant).Select(x=>(int?)x.ArchiveCandidateDays).SingleOrDefaultAsync(ct)??365;
        if(asset.CreatedUtc>DateTimeOffset.UtcNow.AddDays(-days) ||
            !await library.Contents.AnyAsync(x=>x.TenantId==tenant && x.Id==asset.ContentId && x.Status=="Archived",ct) ||
            await library.PlaybackSessions.AnyAsync(x=>x.TenantId==tenant && x.AssetId==asset.Id && x.EndedUtc==null && x.ExpiresUtc>DateTimeOffset.UtcNow,ct)) return null;
        return source;
    }
}
