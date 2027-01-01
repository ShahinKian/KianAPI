#nullable enable
using System.Security.Claims;
using Kian.Core.Globalization;
using Kian.InternetRadio.Api.Tenancy;
using Kian.InternetRadio.Api.Platform.Infrastructure;
using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Api.Platform;

public static class MediaTrackEndpoints
{
    public static void Map(WebApplication app)
    {
        app.MapGet("/api/v1/tenants/{tenant:guid}/media-assets/{asset:guid}/tracks",Read)
            .RequireAuthorization().RequireRateLimiting("tenant-api");
    }
    private static async Task<IResult> Read(Guid tenant,Guid asset,Guid sessionId,MediaAssetDbContext db,LibraryDbContext library,
        TenantAccess access,ClaimsPrincipal user,IConfiguration config,HttpContext http,CancellationToken ct)
    {
        if(!long.TryParse(user.FindFirst(ClaimTypes.NameIdentifier)?.Value, System.Globalization.CultureInfo.InvariantCulture,out var actor) || actor<=0) return Results.NotFound();
        var now=DateTimeOffset.UtcNow;
        var session=await library.PlaybackSessions.AsNoTracking().SingleOrDefaultAsync(x=>x.TenantId==tenant &&
            x.Id==sessionId && x.UserId==actor && x.AssetId==asset && x.EndedUtc==null && x.ExpiresUtc>now,ct);
        if(session is null || session.DrmPackageId is not null || session.HlsVariantId is not Guid version ||
            !await access.Centers(user,tenant).AnyAsync(x=>x.PublicId==session.CenterId,ct) ||
            !await PlaybackAccess.HlsAuthorizedAsync(library,session,http,config,now,ct)) return Results.NotFound();
        if(!await PlaybackAdmission.DeliveryAllowedAsync(library,http,config,tenant,now,ct) || await DrmProtection.IsRequiredAsync(library,tenant,ct) ||
            !await PlaybackWatermark.IsCurrentAsync(library,session,ct) ||
            (HlsSessionEncryption.Enabled(config) && session.HlsKeyVersion is null) ||
            (session.HlsKeyVersion is not null && !await HlsKeyLifecycle.CanDeliverAsync(library,session.HlsKeyVersion,config,ct)))
            return Results.NotFound();
        if(!await db.Assets.AnyAsync(x=>x.TenantId==tenant && x.Id==asset && x.ContentId==session.ContentId && x.Status=="Ready",ct) ||
            !await db.Variants.AnyAsync(x=>x.TenantId==tenant && x.AssetId==asset && x.Id==version && x.Format=="HLS",ct) ||
            await db.VariantDisposals.AnyAsync(x=>x.TenantId==tenant && x.VariantId==version && x.Status=="Held",ct)) return Results.NotFound();
        var rows=await db.VariantTracks.AsNoTracking().Where(x=>x.TenantId==tenant && x.AssetId==asset && x.VariantId==version)
            .OrderBy(x=>x.Rendition).Take(16).ToListAsync(ct);
        var profile=http.RequestServices.GetService<TenantProfileDbContext>();
        var pref=profile is null?null:await profile.PlaybackPreferences.AsNoTracking().SingleOrDefaultAsync(x=>x.TenantId==tenant && x.UserId==actor,ct);
        var ui=http.Items["Kian.ResolvedCulture"] as string;
        var audio=rows.Where(x=>string.Equals(x.Kind, "audio", StringComparison.Ordinal)).ToArray();
        var preferredAudio=audio.Where(x=>x.AudioDescription==(pref?.AudioDescription??false)).ToArray();
        if(preferredAudio.Length==0) preferredAudio=audio;
        var language=LocalePolicy.Match(pref?.AudioCulture??ui,preferredAudio.Select(x=>x.Language).ToArray());
        var chosen=preferredAudio.FirstOrDefault(x=>language is not null && string.Equals(x.Language,language,StringComparison.OrdinalIgnoreCase))
            ??preferredAudio.FirstOrDefault(x=>x.IsDefault)??preferredAudio.FirstOrDefault();
        var mode=pref?.SubtitleMode??"Auto";
        var subs=rows.Where(x=>string.Equals(x.Kind, "subtitle", StringComparison.Ordinal) && (mode switch
        {
            "Auto" or "Subtitles"=>!x.HearingImpaired && !x.Forced,
            "Captions"=>x.HearingImpaired,
            "Forced"=>x.Forced,
            _=>false
        })).ToArray();
        var subLanguage=LocalePolicy.Match(pref?.SubtitleCulture??ui,subs.Select(x=>x.Language).ToArray());
        var chosenSub=subs.FirstOrDefault(x=>subLanguage is not null && string.Equals(x.Language,subLanguage,StringComparison.OrdinalIgnoreCase));
        http.Response.Headers.CacheControl="private, no-store";
        return Results.Ok(new {variantId=version,items=rows.Select(x=>new {x.Rendition,x.Kind,x.Language,x.IsDefault,
            x.Original,x.Dubbed,x.AudioDescription,x.HearingImpaired,x.Forced,recommended=x==chosen || x==chosenSub})});
    }
}
