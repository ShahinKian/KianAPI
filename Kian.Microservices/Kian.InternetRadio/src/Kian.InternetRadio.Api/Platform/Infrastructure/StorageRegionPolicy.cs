#nullable enable
using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;
namespace Kian.InternetRadio.Api.Platform.Infrastructure;
public static class StorageRegionPolicy
{
    public static async Task<bool> AllowsAsync(MediaAssetDbContext db,Guid tenant,string code,CancellationToken ct)
    {
        var country=await db.StorageRegions.AsNoTracking().Where(x=>x.TenantId==tenant).Select(x=>x.Country).SingleOrDefaultAsync(ct);
        if(country is null)return true;
        return await db.StorageLocations.AsNoTracking().AnyAsync(x=>x.Code==code && x.Country==country,ct);
    }
}
