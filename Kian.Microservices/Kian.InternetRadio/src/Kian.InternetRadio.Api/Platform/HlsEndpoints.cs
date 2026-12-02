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
    [GeneratedRegex(@"^seg[0-9]{6}\.ts$")]
    private static partial Regex SegmentPattern();

    public static void Map(WebApplication app)
    {
        app.MapGet("/api/v1/tenants/{tenant:guid}/media-assets/{asset:guid}/hls",
            Manifest).RequireAuthorization().RequireRateLimiting("tenant-api");
    }

    private static async Task<IResult> Manifest(Guid tenant, Guid asset, MediaAssetDbContext db,
        LibraryDbContext library, TenantAccess access, ClaimsPrincipal user, IAmazonS3 storage,
        PrivateMediaOptions options, HttpContext http, CancellationToken ct, Guid sessionId)
    {
        var row = await db.Assets.AsNoTracking().SingleOrDefaultAsync(x => x.TenantId == tenant &&
            x.Id == asset && x.Status == "Ready", ct);
        if (row is null || !long.TryParse(user.FindFirst(ClaimTypes.NameIdentifier)?.Value, out var uid)) return Results.NotFound();
        var session = await library.PlaybackSessions.AsNoTracking().SingleOrDefaultAsync(x => x.Id == sessionId &&
            x.TenantId == tenant && x.UserId == uid && x.ContentId == row.ContentId && x.EndedUtc == null &&
            x.ExpiresUtc > DateTimeOffset.UtcNow, ct);
        if (session is null) return Results.NotFound();
        var centers = await access.Centers(user, tenant).Select(x => x.PublicId).ToListAsync(ct);
        if (!centers.Contains(session.CenterId)) return Results.NotFound();
        var now = DateTimeOffset.UtcNow;
        if (!await library.Contents.AnyAsync(x => x.TenantId == tenant && x.Id == row.ContentId && x.Status == "Published" &&
            library.Publications.Any(p => p.TenantId == tenant && p.ContentId == x.Id && p.CenterId == session.CenterId &&
            p.Enabled && p.StartUtc <= now && (p.EndUtc == null || p.EndUtc > now)), ct)) return Results.NotFound();
        var variant = await db.Variants.AsNoTracking().SingleOrDefaultAsync(x => x.TenantId == tenant &&
            x.AssetId == asset && x.Format == "HLS", ct);
        if (variant is null) return Results.NotFound();
        var prefix = $"tenants/{tenant:D}/assets/{asset:D}/hls/{variant.Id:D}/";
        if (variant.ObjectPrefix != prefix || variant.ManifestName != "index.m3u8") return Results.NotFound();
        using var response = await storage.GetObjectAsync(new GetObjectRequest { BucketName = options.Bucket,
            Key = prefix + "index.m3u8" }, ct);
        if (response.ContentLength > 1024 * 1024) return Results.Problem("Invalid manifest.");
        using var reader = new StreamReader(response.ResponseStream);
        var content = new StringBuilder();
        var expires = DateTime.UtcNow.AddMinutes(15);
        while (await reader.ReadLineAsync(ct) is { } line)
        {
            if (line.Contains("URI=", StringComparison.OrdinalIgnoreCase)) return Results.Problem("Unsupported manifest.");
            if (line.StartsWith('#') || string.IsNullOrWhiteSpace(line)) content.AppendLine(line);
            else
            {
                if (!SegmentPattern().IsMatch(line)) return Results.Problem("Invalid segment.");
                content.AppendLine(storage.GetPreSignedURL(new GetPreSignedUrlRequest
                {
                    BucketName = options.Bucket, Key = prefix + line, Verb = HttpVerb.GET, Expires = expires
                }));
            }
        }
        http.Response.Headers.CacheControl = "private, no-store";
        return Results.Text(content.ToString(), "application/vnd.apple.mpegurl");
    }
}
