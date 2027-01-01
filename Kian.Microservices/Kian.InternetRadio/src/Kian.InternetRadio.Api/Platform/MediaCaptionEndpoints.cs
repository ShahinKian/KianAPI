#nullable enable
using Kian.Core.Globalization;
using System.Security.Claims;
using System.Text;
using Kian.InternetRadio.Api.Platform.Infrastructure;
using Kian.InternetRadio.Api.Tenancy;
using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Api.Platform;

public static class MediaCaptionEndpoints
{
    public static void Map(WebApplication app)
    {
        var g=app.MapGroup("/api/v1/tenants/{tenant:guid}/media-assets/{asset:guid}/captions")
            .RequireAuthorization().RequireRateLimiting("tenant-api");
        g.MapPut("/{language}",Save);
        g.MapGet("/",List);
        g.MapGet("/{caption:guid}",Read);
    }
    public sealed record CaptionRequest(string Label,string Format,string Text,byte[]? RowVersion,string Kind="Subtitles");
    private static async Task<IResult> Save(Guid tenant,Guid asset,string language,CaptionRequest input,
        MediaAssetDbContext db,LibraryDbContext library,TenantPermissionService permissions,MediaStorageQuota quota,
        ClaimsPrincipal user,CancellationToken ct)
    {
        if(!await permissions.AllowsAsync(user,tenant,TenantPermissions.ContentEdit,null,ct)) return Results.NotFound();
        var canonical=LocalePolicy.CanonicalCulture(language);
        if(canonical is null || canonical.Length>20 || input.Kind is not ("Subtitles" or "Captions" or "Forced")) return Results.BadRequest();
        language=canonical.ToLowerInvariant();
        if(language.Length is <2 or >20 || language.Split('-').Any(p=>p.Length is <1 or >8 || p.Any(c=>!char.IsAsciiLetterOrDigit(c))) ||
            string.IsNullOrWhiteSpace(input.Label) || input.Label.Length>80 || input.Text is null) return Results.BadRequest();
        var limit=await quota.LimitAsync(tenant,ct);
        await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
        var media=await db.Assets.SingleOrDefaultAsync(x=>x.TenantId==tenant && x.Id==asset && x.Status=="Ready",ct);
        if(media?.DurationMilliseconds is not long duration) return Results.NotFound();
        if(!await library.Contents.AnyAsync(x=>x.TenantId==tenant && x.Id==media.ContentId && x.Status=="Draft",ct)) return Results.Conflict();
        string vtt;
        try { vtt=CaptionNormalizer.Normalize(input.Text,input.Format,duration); }
        catch(InvalidDataException) { return Results.BadRequest("Invalid caption format or timeline."); }
        var row=await db.Captions.SingleOrDefaultAsync(x=>x.TenantId==tenant && x.AssetId==asset && x.Language==language && x.Kind==input.Kind,ct);
        if(row is null ? input.RowVersion is not null : input.RowVersion is null || input.RowVersion.Length!=8 || !row.RowVersion.SequenceEqual(input.RowVersion)) return Results.Conflict();
        var bytes=Encoding.UTF8.GetByteCount(vtt);
        var delta=bytes-(row?.SizeBytes??0);
        if(delta>0 && !await quota.CanReserveAsync(db,tenant,delta,limit,ct)) return Results.Conflict("Storage quota exceeded.");
        if(row is null)
        {
            if(await db.Captions.CountAsync(x=>x.TenantId==tenant && x.AssetId==asset,ct)>=24) return Results.Conflict("Caption limit reached.");
            row=new MediaCaption { TenantId=tenant,AssetId=asset,Language=language,Kind=input.Kind,CreatedUtc=DateTimeOffset.UtcNow };
            db.Captions.Add(row);
        }
        row.Label=input.Label.Trim(); row.WebVtt=vtt; row.SizeBytes=bytes;
        try { await db.SaveChangesAsync(ct); await tx.CommitAsync(ct); }
        catch(DbUpdateConcurrencyException) { return Results.Conflict(); }
        return Results.Ok(new { row.Id,row.Language,row.Label,row.Kind,row.RowVersion });
    }
    private static async Task<bool> CanRead(Guid tenant,Guid asset,Guid? sessionId,MediaAssetDbContext db,
        LibraryDbContext library,TenantAccess access,TenantPermissionService permissions,ClaimsPrincipal user,IConfiguration configuration,HttpContext http,CancellationToken ct)
    {
        var row=await db.Assets.AsNoTracking().SingleOrDefaultAsync(x=>x.TenantId==tenant && x.Id==asset && x.Status=="Ready",ct);
        if(row is null) return false;
        if(await permissions.AllowsAsync(user,tenant,TenantPermissions.ContentEdit,null,ct)) return true;
        if(!sessionId.HasValue || !long.TryParse(user.FindFirst(ClaimTypes.NameIdentifier)?.Value, System.Globalization.CultureInfo.InvariantCulture,out var uid) || uid<=0) return false;
        var now=DateTimeOffset.UtcNow;
        var session=await library.PlaybackSessions.AsNoTracking().SingleOrDefaultAsync(x=>x.Id==sessionId.Value &&
            x.TenantId==tenant && x.AssetId==asset && x.ContentId==row.ContentId && x.UserId==uid &&
            x.EndedUtc==null && x.ExpiresUtc>now,ct);
        if(session is null || !await access.Centers(user,tenant).AnyAsync(x=>x.PublicId==session.CenterId,ct) ||
            !await PlaybackAdmission.DeliveryAllowedAsync(library,http,configuration,tenant,now,ct) ||
            !await PlaybackAccess.EntitledAsync(library,tenant,row.ContentId,uid,now,ct) ||
            !await PlaybackAccess.IsPublishedAsync(library,tenant,session.CenterId,row.ContentId,now,ct)) return false;
        if(session.DrmPackageId is not null)
            return configuration.GetValue<bool>("MediaProtection:Drm:SessionLicenseEnabled") &&
                await DrmPlaybackEndpoints.AuthorizedPackageAsync(library,db,session,configuration,ct) is not null;
        if(await DrmProtection.IsRequiredAsync(library,tenant,ct) ||
            !await PlaybackWatermark.IsCurrentAsync(library,session,ct)) return false;
        if(HlsSessionEncryption.Enabled(configuration) && session.HlsKeyVersion is null) return false;
        return session.HlsKeyVersion is null ||
            await HlsKeyLifecycle.CanDeliverAsync(library,session.HlsKeyVersion,configuration,ct);
    }
    private static async Task<IResult> List(Guid tenant,Guid asset,MediaAssetDbContext db,LibraryDbContext library,
        TenantAccess access,TenantPermissionService permissions,ClaimsPrincipal user,HttpContext http,IConfiguration configuration,CancellationToken ct,Guid? sessionId=null)
    {
        if(!await CanRead(tenant,asset,sessionId,db,library,access,permissions,user,configuration,http,ct)) return Results.NotFound();
        var rows=await db.Captions.AsNoTracking().Where(x=>x.TenantId==tenant && x.AssetId==asset)
            .OrderBy(x=>x.Language).ThenBy(x=>x.Kind).Select(x=>new { x.Id,x.Language,x.Label,x.Kind,x.RowVersion }).ToListAsync(ct);
        var selected=http.Items["Kian.ResolvedCulture"] as string;
        var preferred=LocalePolicy.Match(selected,rows.Select(x=>x.Language).Distinct(StringComparer.OrdinalIgnoreCase).ToArray());
        var profile=http.RequestServices.GetService<TenantProfileDbContext>();
        PlaybackPreference? playback=null;
        if(profile is not null && long.TryParse(user.FindFirst(ClaimTypes.NameIdentifier)?.Value, System.Globalization.CultureInfo.InvariantCulture,out var actor) && actor>0)
            playback=await profile.PlaybackPreferences.AsNoTracking().SingleOrDefaultAsync(x=>x.TenantId==tenant && x.UserId==actor,ct);
        var mode=playback?.SubtitleMode??"Auto";
        var eligible=rows.Where(x=>string.Equals(mode, "Auto", StringComparison.Ordinal)?string.Equals(x.Kind, "Subtitles", StringComparison.Ordinal):string.Equals(x.Kind, mode, StringComparison.Ordinal)).ToArray();
        var language=LocalePolicy.Match(playback?.SubtitleCulture??selected,eligible.Select(x=>x.Language).Distinct(StringComparer.OrdinalIgnoreCase).ToArray());
        var recommended=string.Equals(mode, "Off", StringComparison.Ordinal)?null:eligible.Where(x=>language is not null && string.Equals(x.Language,language,StringComparison.OrdinalIgnoreCase))
            .Select(x=>(Guid?)x.Id).FirstOrDefault();
        http.Response.Headers.CacheControl="private, no-store";
        return Results.Ok(rows.Select(x=>new {x.Id,x.Language,x.Label,x.Kind,x.RowVersion,
            recommended=x.Id==recommended,matchesUiLanguage=preferred is not null && string.Equals(x.Language,preferred,StringComparison.OrdinalIgnoreCase)}));
    }
    private static async Task<IResult> Read(Guid tenant,Guid asset,Guid caption,MediaAssetDbContext db,LibraryDbContext library,
        TenantAccess access,TenantPermissionService permissions,ClaimsPrincipal user,HttpContext http,IConfiguration configuration,CancellationToken ct,Guid? sessionId=null)
    {
        if(!await CanRead(tenant,asset,sessionId,db,library,access,permissions,user,configuration,http,ct)) return Results.NotFound();
        var vtt=await db.Captions.AsNoTracking().Where(x=>x.TenantId==tenant && x.AssetId==asset && x.Id==caption)
            .Select(x=>x.WebVtt).SingleOrDefaultAsync(ct);
        http.Response.Headers.CacheControl="private, no-store";
        return vtt is null?Results.NotFound():Results.Text(vtt,"text/vtt",Encoding.UTF8);
    }
}
