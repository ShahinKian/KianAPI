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
        var sessionError=await CheckSessionAsync(tenant,library,session,access,user,http,configuration,ct);
        if(sessionError is not null)return sessionError;
        if(session.HlsVariantId is null || (version.HasValue && version!=session.HlsVariantId)) return Results.Conflict("Restart playback for pinned variant.");
        var variant = await db.Variants.AsNoTracking().SingleOrDefaultAsync(x => x.TenantId == tenant &&
            x.AssetId == asset && x.Format == "HLS" && x.Id==session.HlsVariantId, ct);
        if (variant is null) return Results.NotFound();
        var variantError=await CheckVariantAsync(tenant,asset,db,row,variant,rendition,ct);
        if(variantError is not null)return variantError;
        var embedded=session.EmbeddedWatermarkRequired;
        var encrypted=session.HlsKeyVersion!=null;
        var policyError=await CheckProtectionPolicyAsync(library,session,configuration,embedded,encrypted,ct);
        if(policyError is not null)return policyError;
        var encryption=http.RequestServices.GetRequiredService<HlsSessionEncryption>();
        var protectionError=CheckProtectionRequest(session,configuration,embedded,encrypted,keyGroup,keyVersion);
        if(protectionError is not null)return protectionError;
        if(keyGroup.HasValue)
            return await DeliverKeyAsync(keyGroup.Value,keyVersion,version,segment,rendition,encrypted,session,variant,encryption,library,db,configuration,http,ct);
        if(segment is not null)
            return await DeliverSegmentAsync(segment,rendition,version,keyVersion,embedded,encrypted,session,variant,segmentConcurrency,encryption,library,db,router,configuration,health,http,ct);
        return await DeliverPlaylistAsync(sessionId,rendition,keyVersion,encrypted,session,variant,encryption,library,db,router,configuration,health,http,ct);
    }
    private static async Task<IResult?> CheckProtectionPolicyAsync(LibraryDbContext library,PlaybackSession session,IConfiguration configuration,bool embedded,bool encrypted,CancellationToken ct)
    {
        if(session.HlsKeyVersion is not null && !await HlsKeyLifecycle.CanDeliverAsync(library,session.HlsKeyVersion,configuration,ct))
            return Results.StatusCode(410);
        if((HlsSessionEncryption.Enabled(configuration) && !encrypted) ||
            (session.WatermarkCode!=null && configuration.GetValue<bool>("MediaProtection:EmbeddedSessionWatermarkEnabled") && !embedded))
            return Results.Conflict("Restart playback for current protection policy.");
        return null;
    }

    private static IResult? CheckProtectionRequest(PlaybackSession session,IConfiguration configuration,bool embedded,bool encrypted,int? keyGroup,string? keyVersion)
    {
        // Versions are pinned in child playlist, segment and key URLs.
        if(keyVersion is not null && !HlsSessionEncryption.ValidVersion(keyVersion)) return Results.BadRequest();
        if(!encrypted && (keyGroup.HasValue || keyVersion is not null)) return Results.NotFound();
        if(keyVersion is not null && !string.Equals(keyVersion,session.HlsKeyVersion,StringComparison.Ordinal)) return Results.NotFound();
        if((embedded || encrypted) && !configuration.GetValue<bool>("Storage:HlsSegmentProxyEnabled"))
            return Results.StatusCode(503);
        return null;
    }

    private static async Task<IResult?> CheckSessionAsync(Guid tenant,LibraryDbContext library,PlaybackSession session,TenantAccess access,ClaimsPrincipal user,HttpContext http,IConfiguration configuration,CancellationToken ct)
    {
        if(await DrmProtection.IsRequiredAsync(library,tenant,ct)) return Results.StatusCode(410);
        if(!await PlaybackWatermark.IsCurrentAsync(library,session,ct)) return Results.Conflict("Restart playback for current protection policy.");
        var centers = await access.Centers(user, tenant).Select(x => x.PublicId).ToListAsync(ct);
        if (!centers.Contains(session.CenterId)) return Results.NotFound();
        var now = DateTimeOffset.UtcNow;
        if (!await PlaybackAccess.HlsAuthorizedAsync(library,session,http,configuration,now,ct)) return Results.NotFound();
        if(!await PlaybackAdmission.DeliveryAllowedAsync(library,http,configuration,tenant,now,ct))return Results.StatusCode(403);
        return null;
    }

    private static async Task<IResult?> CheckVariantAsync(Guid tenant,Guid asset,MediaAssetDbContext db,MediaAsset row,MediaVariant variant,string? rendition,CancellationToken ct)
    {
        if(await db.VariantDisposals.AnyAsync(x=>x.TenantId==tenant && x.VariantId==variant.Id && x.Status=="Held",ct))
            return Results.StatusCode(410);
        if (row.ContentType.StartsWith("video/",StringComparison.Ordinal) &&
            await db.WatermarkPolicies.AnyAsync(x=>x.TenantId==tenant && x.Enabled && (variant.WatermarkRevision==null || x.Revision!=variant.WatermarkRevision),ct))
            return Results.Conflict("Video requires watermark reprocessing.");
        var prefix = $"tenants/{tenant:D}/assets/{asset:D}/hls/{variant.Id:D}/";
        if (!string.Equals(variant.ObjectPrefix, prefix, StringComparison.Ordinal) || variant.ManifestName is not ("index.m3u8" or "master.m3u8")) return Results.NotFound();
        if (rendition is not null && (!string.Equals(variant.ManifestName, "master.m3u8", StringComparison.Ordinal) || !RenditionPattern().IsMatch(rendition)))
            return Results.NotFound();
        return null;
    }

    private static async Task<IResult> DeliverKeyAsync(int keyGroup,string? keyVersion,Guid? version,string? segment,string? rendition,bool encrypted,PlaybackSession session,MediaVariant variant,HlsSessionEncryption encryption,LibraryDbContext library,MediaAssetDbContext db,IConfiguration configuration,HttpContext http,CancellationToken ct)
    {
        if(!encrypted || segment is not null || !version.HasValue || keyVersion is null ||
            keyGroup is <0 or >99999 || (string.Equals(variant.ManifestName, "master.m3u8", StringComparison.Ordinal) && rendition is null) ||
            rendition?.StartsWith("s",StringComparison.Ordinal)==true) return Results.NotFound();
        http.Response.Headers.CacheControl="private, no-store";
        try
        {
            var key=await encryption.DeriveAsync(session,variant.Id,rendition,keyGroup,keyVersion,ct);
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

    private static async Task<IResult> DeliverSegmentAsync(string segment,string? rendition,Guid? version,string? keyVersion,bool embedded,bool encrypted,PlaybackSession session,MediaVariant variant,HlsSegmentConcurrency? segmentConcurrency,HlsSessionEncryption encryption,LibraryDbContext library,MediaAssetDbContext db,MediaStorageRouter router,IConfiguration configuration,StorageHealthRegistry health,HttpContext http,CancellationToken ct)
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

    private static async Task<IResult> DeliverPlaylistAsync(Guid sessionId,string? rendition,string? keyVersion,bool encrypted,PlaybackSession session,MediaVariant variant,HlsSessionEncryption encryption,LibraryDbContext library,MediaAssetDbContext db,MediaStorageRouter router,IConfiguration configuration,StorageHealthRegistry health,HttpContext http,CancellationToken ct)
    {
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
        var segmentPrefix=handle.Prefix+folder;
        using var response=handle.Response;
        if (response.ContentLength > 1024 * 1024) return Results.Problem("Invalid manifest.");
        using var reader = new StreamReader(response.ResponseStream);
        var content = new StringBuilder();
        var expires = session.ExpiresUtc.UtcDateTime;
        if(expires<=DateTime.UtcNow.AddSeconds(5))return Results.StatusCode(410);
        while (await reader.ReadLineAsync(ct) is { } line)
        {
            var error=await AppendPlaylistLineAsync(line,master,encrypted,sessionId,variant.Id,rendition,versionQuery,session,configuration,handle.Target,segmentPrefix,expires,content);
            if(error is not null)return error;
        }
        if(!await StillAuthorized(library,db,session,configuration,http,ct)) return Results.StatusCode(410);
        http.Response.Headers.CacheControl = "private, no-store";
        return Results.Text(content.ToString(), "application/vnd.apple.mpegurl");
    }

    private static async Task<IResult?> AppendPlaylistLineAsync(string line,bool master,bool encrypted,Guid sessionId,Guid variantId,string? rendition,string versionQuery,PlaybackSession session,IConfiguration configuration,MediaStorageTarget target,string segmentPrefix,DateTime expires,StringBuilder content)
    {
        if (line.Contains("URI=",StringComparison.OrdinalIgnoreCase))
        {
            if (!master || !line.StartsWith("#EXT-X-MEDIA:",StringComparison.Ordinal))
                return Results.Problem("Unsupported manifest.");
            var match=Regex.Match(line,",URI=\"(?<rendition>[as][0-7])/index\\.m3u8\"$", System.Text.RegularExpressions.RegexOptions.ExplicitCapture, TimeSpan.FromSeconds(1));
            if (!match.Success || line.IndexOf("URI=",StringComparison.OrdinalIgnoreCase)!=match.Index+1)
                return Results.Problem("Invalid track URI.");
            content.AppendLine(line[..match.Index]+$",URI=\"?sessionId={sessionId:D}&version={variantId:D}&rendition={match.Groups["rendition"].Value}{versionQuery}\"");
            return null;
        }
        if (line.StartsWith('#') || string.IsNullOrWhiteSpace(line)) content.AppendLine(line);
        else
        {
            if (master)
            {
                var parts = line.Split('/');
                if (parts.Length != 2 || !RenditionPattern().IsMatch(parts[0]) || !string.Equals(parts[1], "index.m3u8", StringComparison.Ordinal))
                    return Results.Problem("Invalid rendition.");
                content.AppendLine($"?sessionId={sessionId:D}&version={variantId:D}&rendition={parts[0]}{versionQuery}");
                return null;
            }
            if (!SegmentPattern().IsMatch(line)) return Results.Problem("Invalid segment.");
            if(encrypted && line.EndsWith(".ts",StringComparison.Ordinal))
            {
                var sequence=HlsSessionEncryption.Sequence(line);
                var group=sequence/HlsSessionEncryption.SegmentsPerKey;
                var iv=Convert.ToHexString(HlsSessionEncryption.Iv(sequence));
                var keyUri=$"?sessionId={sessionId:D}&version={variantId:D}"+
                    (rendition is null?"":$"&rendition={rendition}")+$"&keyGroup={group}{versionQuery}";
                content.AppendLine($"#EXT-X-KEY:METHOD=AES-128,URI=\"{keyUri}\",IV=0x{iv}");
            }
            if(session.RegionalCountry is not null || configuration.GetValue<bool>("Storage:HlsSegmentProxyEnabled"))
            {
                content.AppendLine($"?sessionId={sessionId:D}&version={variantId:D}"+
                    (rendition is null?"":$"&rendition={rendition}")+$"&segment={line}{versionQuery}");
                return null;
            }
            content.AppendLine(await target.Client.GetPreSignedURLAsync(new GetPreSignedUrlRequest
            {
                BucketName = target.Options.Bucket, Key = segmentPrefix + line, Verb = HttpVerb.GET, Expires = expires
            }));
        }
        return null;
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
