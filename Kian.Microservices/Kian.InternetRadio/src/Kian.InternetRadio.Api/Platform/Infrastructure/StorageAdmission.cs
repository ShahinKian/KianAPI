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
        return bytes<=location.CapacityBytes && originals<=location.CapacityBytes-bytes &&
            reserved<=location.CapacityBytes-bytes-originals && variants<=location.CapacityBytes-bytes-originals-reserved;
    }
    public static async Task<string?> SelectAsync(MediaAssetDbContext db,MediaStorageRouter router,Guid tenant,long bytes,CancellationToken ct)
    {
        var code=await db.StoragePlacements.Where(x=>x.TenantId==tenant).Select(x=>x.LocationCode).SingleOrDefaultAsync(ct)??"primary";
        return router.Contains(code) && await FitsAsync(db,code,bytes,ct)?code:null;
    }
}
