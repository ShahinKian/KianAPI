using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Api.Platform.Infrastructure;

public static class StorageAdmission
{
    // Caller holds a serializable transaction covering admission and reservation.
    public static async Task<bool> FitsAsync(MediaAssetDbContext db,string code,long bytes,CancellationToken ct,bool newAsset=true)
    {
        var location=await db.StorageLocations.AsNoTracking().SingleOrDefaultAsync(x=>x.Code==code,ct);
        if(location is null || (newAsset && !location.Enabled) || bytes<0) return false;
        if(location.CapacityBytes==0) return true;
        var originals=await db.Assets.Where(x=>x.StorageLocationCode==code && x.Status!="Deleted")
            .SumAsync(x=>(long?)x.SizeBytes,ct)??0;
        var reserved=await db.Assets.Where(x=>x.StorageLocationCode==code)
            .SumAsync(x=>(long?)x.ReservedDerivativeBytes,ct)??0;
        var variants=await db.Variants.Where(x=>x.StorageLocationCode==code)
            .SumAsync(x=>(long?)x.SizeBytes,ct)??0;
        var replicas=await db.Replicas.Where(x=>x.DestinationCode==code).SumAsync(x=>(long?)x.SizeBytes,ct)??0;
        replicas+=await db.VariantReplicas.Where(x=>x.DestinationCode==code).SumAsync(x=>(long?)x.SizeBytes,ct)??0;
        replicas+=await db.Relocations.Where(x=> ((x.Status=="PendingVerification" || x.Status=="CancelHeld") && x.DestinationCode==code) ||
            (x.Status=="Promoted" && x.SourceCode==code)).SumAsync(x=>(long?)x.SizeBytes,ct)??0;
        replicas+=await db.VariantRelocations.Where(x=>((x.Status=="Pending" || x.Status=="CancelHeld") && x.DestinationCode==code) ||
            (x.Status=="Promoted" && x.SourceCode==code)).SumAsync(x=>(long?)x.SizeBytes,ct)??0;
        return bytes<=location.CapacityBytes && originals<=location.CapacityBytes-bytes &&
            reserved<=location.CapacityBytes-bytes-originals && variants<=location.CapacityBytes-bytes-originals-reserved && replicas<=location.CapacityBytes-bytes-originals-reserved-variants;
    }
    public static async Task<string?> SelectAsync(MediaAssetDbContext db,MediaStorageRouter router,Guid tenant,long bytes,CancellationToken ct,bool automatic=false)
    {
        var code=await db.StoragePlacements.Where(x=>x.TenantId==tenant).Select(x=>x.LocationCode).SingleOrDefaultAsync(ct);
        if(code is not null || !automatic)
        {
            code??="primary";
            return router.Contains(code) && await StorageRegionPolicy.AllowsAsync(db,tenant,code,ct) && await db.StorageLocations.AnyAsync(x=>x.Code==code && !x.IsArchive,ct) && await FitsAsync(db,code,bytes,ct)?code:null;
        }
        // Only explicitly bounded, enabled destinations participate in automatic placement.
        var candidates=await db.StorageLocations.AsNoTracking().Where(x=>x.Enabled && !x.IsArchive && x.CapacityBytes>0).ToListAsync(ct);
        var originals=await db.Assets.Where(x=>x.Status!="Deleted").GroupBy(x=>x.StorageLocationCode)
            .Select(g=>new { Code=g.Key,Bytes=g.Sum(x=>x.SizeBytes) }).ToListAsync(ct);
        var reservations=await db.Assets.GroupBy(x=>x.StorageLocationCode)
            .Select(g=>new { Code=g.Key,Bytes=g.Sum(x=>x.ReservedDerivativeBytes) }).ToListAsync(ct);
        var variants=await db.Variants.GroupBy(x=>x.StorageLocationCode)
            .Select(g=>new { Code=g.Key,Bytes=g.Sum(x=>x.SizeBytes) }).ToListAsync(ct);
        var copies=await db.Replicas.GroupBy(x=>x.DestinationCode)
            .Select(g=>new { Code=g.Key,Bytes=g.Sum(x=>x.SizeBytes) }).ToListAsync(ct);
        var variantCopies=await db.VariantReplicas.GroupBy(x=>x.DestinationCode)
            .Select(g=>new { Code=g.Key,Bytes=g.Sum(x=>x.SizeBytes) }).ToListAsync(ct);
        var moves=await db.Relocations.Where(x=>x.Status!="Released")
            .GroupBy(x=>x.Status=="Promoted"?x.SourceCode:x.DestinationCode)
            .Select(g=>new { Code=g.Key,Bytes=g.Sum(x=>x.SizeBytes) }).ToListAsync(ct);
        var variantMoves=await db.VariantRelocations.Where(x=>x.Status!="Released")
            .GroupBy(x=>x.Status=="Promoted"?x.SourceCode:x.DestinationCode)
            .Select(g=>new { Code=g.Key,Bytes=g.Sum(x=>x.SizeBytes) }).ToListAsync(ct);
        var ranked=candidates.Where(x=>router.Contains(x.Code)).Select(x=>new {
            x.Code, Free=(decimal)x.CapacityBytes-(originals.FirstOrDefault(a=>string.Equals(a.Code, x.Code, StringComparison.Ordinal))?.Bytes??0)
                -(reservations.FirstOrDefault(a=>string.Equals(a.Code, x.Code, StringComparison.Ordinal))?.Bytes??0)-(variants.FirstOrDefault(a=>string.Equals(a.Code, x.Code, StringComparison.Ordinal))?.Bytes??0)-(copies.FirstOrDefault(a=>string.Equals(a.Code, x.Code, StringComparison.Ordinal))?.Bytes??0)-(variantCopies.FirstOrDefault(a=>string.Equals(a.Code, x.Code, StringComparison.Ordinal))?.Bytes??0)-(moves.FirstOrDefault(a=>string.Equals(a.Code, x.Code, StringComparison.Ordinal))?.Bytes??0)-(variantMoves.FirstOrDefault(a=>string.Equals(a.Code, x.Code, StringComparison.Ordinal))?.Bytes??0)
        }).Where(x=>x.Free>=bytes).OrderByDescending(x=>x.Free).ThenBy(x=>x.Code,StringComparer.Ordinal);
        foreach(var candidateCode in ranked.Select(candidate=>candidate.Code))
            if(await StorageRegionPolicy.AllowsAsync(db,tenant,candidateCode,ct) && await FitsAsync(db,candidateCode,bytes,ct)) return candidateCode;
        return null;
    }
}
