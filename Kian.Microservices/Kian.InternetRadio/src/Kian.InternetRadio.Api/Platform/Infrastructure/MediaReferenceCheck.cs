using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Api.Platform.Infrastructure;

public sealed class MediaReferenceCheck(IServiceProvider services)
{
    // All modules must be available; absence of a connection is not proof of no references.
    public async Task<bool> IsUnreferencedAsync(Guid tenant,Guid asset,string key,CancellationToken ct)
    {
        var library=services.GetService<LibraryDbContext>();
        var advertising=services.GetService<AdvertisingDbContext>();
        var streaming=services.GetService<StreamingDbContext>();
        var portal=services.GetService<PortalDbContext>();
        if (library is null || advertising is null || streaming is null || portal is null) return false;
        var prefix=$"tenants/{tenant:D}/assets/{asset:D}/";
        var id=asset.ToString("D");
        if (await library.PlaybackSessions.AnyAsync(x=>x.TenantId==tenant && x.AssetId==asset &&
            x.EndedUtc==null && x.ExpiresUtc>DateTimeOffset.UtcNow,ct)) return false;
        if (await advertising.Set<AdCreative>().AnyAsync(x=>x.MediaKey.StartsWith(prefix),ct)) return false;
        if (await streaming.Set<BroadcastSlot>().AnyAsync(x=>x.AssetId==asset || x.FallbackAssetId==asset,ct) ||
            await streaming.Set<LiveRecording>().AnyAsync(x=>x.MediaAssetId==asset || x.StorageKey.StartsWith(prefix),ct) ||
            await streaming.Set<LiveChannel>().AnyAsync(x=>x.PosterKey.StartsWith(prefix),ct) ||
            await streaming.Set<LiveOutput>().AnyAsync(x=>x.PlaybackKey.StartsWith(prefix),ct)) return false;
        if (await portal.Set<TenantPortal>().AnyAsync(x=>x.LogoKey.StartsWith(prefix) ||
            x.ThemeJson.Contains(id) || x.ThemeJson.Contains(key),ct) ||
            await portal.Set<PortalPage>().AnyAsync(x=>x.LayoutJson.Contains(id) || x.LayoutJson.Contains(key),ct)) return false;
        return true;
    }
}
