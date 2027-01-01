using System.Security.Claims;
using System.Text;
using System.Text.RegularExpressions;
using Amazon.S3;
using Amazon.S3.Model;
using Kian.InternetRadio.Api.Platform.Infrastructure;
using Kian.InternetRadio.Api.Tenancy;
using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Api.Platform;

public static partial class HlsEndpoints
{
    [GeneratedRegex(@"^seg[0-9]{6}\.(ts|vtt)$", System.Text.RegularExpressions.RegexOptions.ExplicitCapture, 1000)]
    private static partial Regex SegmentPattern();

    [GeneratedRegex(@"^(v[0-9]{1,4}|[as][0-7])$", System.Text.RegularExpressions.RegexOptions.ExplicitCapture, 1000)]
    private static partial Regex RenditionPattern();

    public static void Map(WebApplication app)
    {
        app.MapGet("/api/v1/tenants/{tenant:guid}/media-assets/{asset:guid}/hls",
            Manifest).RequireAuthorization().RequireRateLimiting("tenant-api");
    }

    private static async Task<IResult> Manifest(Guid tenant, Guid asset, MediaAssetDbContext db,
        LibraryDbContext library, TenantAccess access, ClaimsPrincipal user, MediaStorageRouter router, IConfiguration configuration, StorageHealthRegistry health, HttpContext http, CancellationToken ct, Guid sessionId, string? rendition = null, Guid? version = null, string? segment = null, HlsSegmentConcurrency? segmentConcurrency = null, int? keyGroup = null, string? keyVersion = null)
    {
        var row = await db.Assets.AsNoTracking().SingleOrDefaultAsync(x => x.TenantId == tenant &&
            x.Id == asset && x.Status == "Ready", ct);
        if (row is null || !long.TryParse(user.FindFirst(ClaimTypes.NameIdentifier)?.Value, System.Globalization.CultureInfo.InvariantCulture, out var uid)) return Results.NotFound();
        var session = await library.PlaybackSessions.AsNoTracking().SingleOrDefaultAsync(x => x.Id == sessionId &&
            x.TenantId == tenant && x.UserId == uid && x.ContentId == row.ContentId && x.AssetId == asset && x.EndedUtc == null &&
            x.ExpiresUtc > DateTimeOffset.UtcNow, ct);
        if (session is null) return Results.NotFound();
        if(await DrmProtection.IsRequiredAsync(library,tenant,ct)) return Results.StatusCode(410);
        if(!await PlaybackWatermark.IsCurrentAsync(library,session,ct)) return Results.Conflict("Restart playback for current protection policy.");
        var centers = await access.Centers(user, tenant).Select(x => x.PublicId).ToListAsync(ct);
        if (!centers.Contains(session.CenterId)) return Results.NotFound();
        var now = DateTimeOffset.UtcNow;
        if (!await PlaybackAccess.HlsAuthorizedAsync(library,session,http,configuration,now,ct)) return Results.NotFound();
        if(!await PlaybackAdmission.DeliveryAllowedAsync(library,http,configuration,tenant,now,ct))return Results.StatusCode(403);
        if(session.HlsVariantId is null || (version.HasValue && version!=session.HlsVariantId)) return Results.Conflict("Restart playback for pinned variant.");
        var variant = await db.Variants.AsNoTracking().SingleOrDefaultAsync(x => x.TenantId == tenant &&
            x.AssetId == asset && x.Format == "HLS" && x.Id==session.HlsVariantId, ct);
        if (variant is null) return Results.NotFound();
        if(await db.VariantDisposals.AnyAsync(x=>x.TenantId==tenant && x.VariantId==variant.Id && x.Status=="Held",ct))
            return Results.StatusCode(410);
        if (row.ContentType.StartsWith("video/",StringComparison.Ordinal) &&
            await db.WatermarkPolicies.AnyAsync(x=>x.TenantId==tenant && x.Enabled && (variant.WatermarkRevision==null || x.Revision!=variant.WatermarkRevision),ct))
            return Results.Conflict("Video requires watermark reprocessing.");
        var prefix = $"tenants/{tenant:D}/assets/{asset:D}/hls/{variant.Id:D}/";
        if (!string.Equals(variant.ObjectPrefix, prefix, StringComparison.Ordinal) || variant.ManifestName is not ("index.m3u8" or "master.m3u8")) return Results.NotFound();
        if (rendition is not null && (!string.Equals(variant.ManifestName, "master.m3u8", StringComparison.Ordinal) || !RenditionPattern().IsMatch(rendition)))
            return Results.NotFound();
        var embedded=session.EmbeddedWatermarkRequired;
        var encrypted=session.HlsKeyVersion!=null;
        if(session.HlsKeyVersion is not null && !await HlsKeyLifecycle.CanDeliverAsync(library,session.HlsKeyVersion,configuration,ct))
            return Results.StatusCode(410);
        if((HlsSessionEncryption.Enabled(configuration) && !encrypted) ||
            (session.WatermarkCode!=null && configuration.GetValue<bool>("MediaProtection:EmbeddedSessionWatermarkEnabled") && !embedded))
            return Results.Conflict("Restart playback for current protection policy.");
        var encryption=http.RequestServices.GetRequiredService<HlsSessionEncryption>();
        // Versions are pinned in child playlist, segment and key URLs.
        if(keyVersion is not null && !HlsSessionEncryption.ValidVersion(keyVersion)) return Results.BadRequest();
        if(!encrypted && (keyGroup.HasValue || keyVersion is not null)) return Results.NotFound();
        if(keyVersion is not null && !string.Equals(keyVersion,session.HlsKeyVersion,StringComparison.Ordinal)) return Results.NotFound();
        if((embedded || encrypted) && !configuration.GetValue<bool>("Storage:HlsSegmentProxyEnabled"))
            return Results.StatusCode(503);
        if(keyGroup.HasValue)
        {
            if(!encrypted || segment is not null || !version.HasValue || keyVersion is null ||
                keyGroup.Value is <0 or >99999 || (string.Equals(variant.ManifestName, "master.m3u8", StringComparison.Ordinal) && rendition is null) ||
                rendition?.StartsWith("s",StringComparison.Ordinal)==true) return Results.NotFound();
            http.Response.Headers.CacheControl="private, no-store";
            try
            {
                var key=await encryption.DeriveAsync(session,variant.Id,rendition,keyGroup.Value,keyVersion,ct);
                try
                {
                    if(!await StillAuthorized(library,db,session,configuration,http,ct))
                    {
                        System.Security.Cryptography.CryptographicOperations.ZeroMemory(key);
                        return Results.StatusCode(410);
                    }
                    return new HlsKeyResponse(key);
                }
                catch { System.Security.Cryptography.CryptographicOperations.ZeroMemory(key); throw; }
            }
            catch(Exception) { return Results.StatusCode(503); }
        }
        if(segment is not null)
        {
            if(!configuration.GetValue<bool>("Storage:HlsSegmentProxyEnabled") || !version.HasValue ||
                !SegmentPattern().IsMatch(segment) || (string.Equals(variant.ManifestName, "master.m3u8", StringComparison.Ordinal) && rendition is null))
                return Results.NotFound();
            if(encrypted && segment.EndsWith(".ts",StringComparison.Ordinal) && keyVersion is null) return Results.NotFound();
            if(segmentConcurrency is null || !segmentConcurrency.TryEnter()) return Results.StatusCode(429);
            // Hold the concurrency slot until the buffered response is finished.
            http.Response.OnCompleted(()=>{ segmentConcurrency.Exit(); return Task.CompletedTask; });
            var segmentBytes=await HlsSegmentSource.ReadAsync(db,router,variant,
                (rendition is null?"":rendition+"/")+segment,configuration,health,ct);
            if(segmentBytes is null) return Results.StatusCode(503);
            if(embedded && segment.EndsWith(".ts",StringComparison.Ordinal) &&
                (rendition is null || rendition.StartsWith("v",StringComparison.Ordinal)))
            {
                var renderer=http.RequestServices.GetRequiredService<SessionWatermarkCache>();
                try
                {
                    var protectedBytes=await renderer.RenderAsync(segmentBytes,session,variant.Id,rendition,segment,ct);
                    if(protectedBytes is null) { http.Response.Headers.RetryAfter="1"; return Results.StatusCode(429); }
                    segmentBytes=protectedBytes;
                }
                catch(Exception) when(!ct.IsCancellationRequested)
                { return Results.StatusCode(503); }
            }
            if(encrypted && segment.EndsWith(".ts",StringComparison.Ordinal))
            {
                try { segmentBytes=await encryption.EncryptAsync(segmentBytes,session,variant.Id,rendition,segment,keyVersion!,ct); }
                catch(Exception) { return Results.StatusCode(503); }
            }
            if(!await StillAuthorized(library,db,session,configuration,http,ct)) return Results.StatusCode(410);
            http.Response.Headers.CacheControl="private, no-store";
            return Results.Bytes(segmentBytes,segment.EndsWith(".vtt",StringComparison.Ordinal)?"text/vtt":"video/mp2t");
        }
        if(encrypted)
        {
            try { keyVersion??=session.HlsKeyVersion; await encryption.ValidateMaterialAsync(keyVersion!,ct); }
            catch(Exception) { return Results.StatusCode(503); }
        }
        var versionQuery=encrypted?$"&keyVersion={keyVersion}":"";
        var master = string.Equals(variant.ManifestName, "master.m3u8", StringComparison.Ordinal) && rendition is null;
        var folder=rendition is null?"":rendition+"/";
        var relative=master?"master.m3u8":folder+"index.m3u8";
        var handle=await HlsManifestSource.OpenAsync(db,router,variant,relative,configuration,health,ct);
        if(handle is null) return Results.StatusCode(503);
        var (storage,options)=handle.Target;
        var segmentPrefix=handle.Prefix+folder;
        using var response=handle.Response;
        if (response.ContentLength > 1024 * 1024) return Results.Problem("Invalid manifest.");
        using var reader = new StreamReader(response.ResponseStream);
        var content = new StringBuilder();
        var expires = session.ExpiresUtc.UtcDateTime;
        if(expires<=DateTime.UtcNow.AddSeconds(5))return Results.StatusCode(410);
        while (await reader.ReadLineAsync(ct) is { } line)
        {
            if (line.Contains("URI=",StringComparison.OrdinalIgnoreCase))
            {
                if (!master || !line.StartsWith("#EXT-X-MEDIA:",StringComparison.Ordinal))
                    return Results.Problem("Unsupported manifest.");
                var match=Regex.Match(line,",URI=\"(?<rendition>[as][0-7])/index\\.m3u8\"$", System.Text.RegularExpressions.RegexOptions.ExplicitCapture, TimeSpan.FromSeconds(1));
                if (!match.Success || line.IndexOf("URI=",StringComparison.OrdinalIgnoreCase)!=match.Index+1)
                    return Results.Problem("Invalid track URI.");
                content.AppendLine(line[..match.Index]+$",URI=\"?sessionId={sessionId:D}&version={variant.Id:D}&rendition={match.Groups["rendition"].Value}{versionQuery}\"");
                continue;
            }
            if (line.StartsWith('#') || string.IsNullOrWhiteSpace(line)) content.AppendLine(line);
            else
            {
                if (master)
                {
                    var parts = line.Split('/');
                    if (parts.Length != 2 || !RenditionPattern().IsMatch(parts[0]) || !string.Equals(parts[1], "index.m3u8", StringComparison.Ordinal))
                        return Results.Problem("Invalid rendition.");
                    content.AppendLine($"?sessionId={sessionId:D}&version={variant.Id:D}&rendition={parts[0]}{versionQuery}");
                    continue;
                }
                if (!SegmentPattern().IsMatch(line)) return Results.Problem("Invalid segment.");
                if(encrypted && line.EndsWith(".ts",StringComparison.Ordinal))
                {
                    var sequence=HlsSessionEncryption.Sequence(line);
                    var group=sequence/HlsSessionEncryption.SegmentsPerKey;
                    var iv=Convert.ToHexString(HlsSessionEncryption.Iv(sequence));
                    var keyUri=$"?sessionId={sessionId:D}&version={variant.Id:D}"+
                        (rendition is null?"":$"&rendition={rendition}")+$"&keyGroup={group}{versionQuery}";
                    content.AppendLine($"#EXT-X-KEY:METHOD=AES-128,URI=\"{keyUri}\",IV=0x{iv}");
                }
                if(session.RegionalCountry is not null || configuration.GetValue<bool>("Storage:HlsSegmentProxyEnabled"))
                {
                    content.AppendLine($"?sessionId={sessionId:D}&version={variant.Id:D}"+
                        (rendition is null?"":$"&rendition={rendition}")+$"&segment={line}{versionQuery}");
                    continue;
                }
                content.AppendLine(await storage.GetPreSignedURLAsync(new GetPreSignedUrlRequest
                {
                    BucketName = options.Bucket, Key = segmentPrefix + line, Verb = HttpVerb.GET, Expires = expires
                }));
            }
        }
        if(!await StillAuthorized(library,db,session,configuration,http,ct)) return Results.StatusCode(410);
        http.Response.Headers.CacheControl = "private, no-store";
        return Results.Text(content.ToString(), "application/vnd.apple.mpegurl");
    }
    private static async Task<bool> StillAuthorized(LibraryDbContext db,MediaAssetDbContext media,PlaybackSession session,IConfiguration config,HttpContext http,CancellationToken ct)
    {
        var now=DateTimeOffset.UtcNow;
        if(!await http.RequestServices.GetRequiredService<TenantAccess>().Centers(http.User,session.TenantId).AnyAsync(x=>x.PublicId==session.CenterId,ct))return false;
        if(!await media.Assets.AnyAsync(x=>x.TenantId==session.TenantId && x.Id==session.AssetId && x.ContentId==session.ContentId && x.Status=="Ready",ct) ||
            !await media.Variants.AnyAsync(x=>x.TenantId==session.TenantId && x.AssetId==session.AssetId && x.Id==session.HlsVariantId && x.Format=="HLS" &&
                (session.MediaKind!="Video" || !media.WatermarkPolicies.Any(w=>w.TenantId==session.TenantId && w.Enabled && (x.WatermarkRevision==null || w.Revision!=x.WatermarkRevision))),ct) ||
            await media.VariantDisposals.AnyAsync(x=>x.TenantId==session.TenantId && x.VariantId==session.HlsVariantId && x.Status=="Held",ct))return false;
        return await PlaybackAdmission.DeliveryAllowedAsync(db,http,config,session.TenantId,now,ct) && !await DrmProtection.IsRequiredAsync(db,session.TenantId,ct) && await db.PlaybackSessions.AnyAsync(x=>x.Id==session.Id && x.TenantId==session.TenantId &&
            x.UserId==session.UserId && x.EndedUtc==null && x.ExpiresUtc>now,ct) &&
            (session.HlsKeyVersion is null || await HlsKeyLifecycle.CanDeliverAsync(db,session.HlsKeyVersion,config,ct)) &&
            await PlaybackWatermark.IsCurrentAsync(db,session,ct) &&
            await PlaybackAccess.HlsAuthorizedAsync(db,session,http,config,now,ct);
    }
}
