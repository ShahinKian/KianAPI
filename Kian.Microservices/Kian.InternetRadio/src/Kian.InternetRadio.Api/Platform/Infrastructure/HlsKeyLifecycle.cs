using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Api.Platform.Infrastructure;

public static class HlsKeyLifecycle
{
    public static bool Enabled(IConfiguration configuration)=>configuration.GetValue<bool>("MediaProtection:ManagedHlsKeysEnabled");
    public static async Task<string> ActiveAsync(LibraryDbContext db,HlsSessionEncryption encryption,IConfiguration configuration,CancellationToken ct)
    {
        if(!Enabled(configuration)) return await encryption.ActiveVersionAsync(ct);
        var version=await db.HlsKeyVersions.AsNoTracking().Where(x=>x.Status=="Active").Select(x=>x.Version).SingleOrDefaultAsync(ct)
            ?? throw new InvalidOperationException("No managed HLS key is active.");
        await encryption.ValidateMaterialAsync(version,ct);
        return version;
    }
    public static Task<bool> CanDeliverAsync(LibraryDbContext db,string version,IConfiguration configuration,CancellationToken ct)=>
        !Enabled(configuration)?Task.FromResult(true):db.HlsKeyVersions.AnyAsync(x=>x.Version==version && (x.Status=="Active" || x.Status=="Retired"),ct);
}
