using System.Security.Claims;
using Amazon.S3;
using Amazon.S3.Model;
using Kian.InternetRadio.Api.Platform.Infrastructure;
using Kian.InternetRadio.Api.Tenancy;
using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Api.Platform;

public static class MediaPreviewEndpoints
{
    public static void Map(WebApplication app)
    {
        app.MapGet("/api/v1/tenants/{tenant:guid}/media-assets/{asset:guid}/preview/{kind}",Read)
            .RequireAuthorization().RequireRateLimiting("tenant-api");
    }

    private static async Task<IResult> Read(Guid tenant,Guid asset,string kind,MediaAssetDbContext db,
        LibraryDbContext library,TenantAccess access,TenantPermissionService permissions,ClaimsPrincipal user,
        MediaStorageRouter router,HttpContext http,CancellationToken ct)
    {
        var format = kind switch { "thumbnail"=>"Thumbnail","waveform"=>"Waveform",_=>null };
        if (format is null) return Results.NotFound();
        if (!await access.Companies(user).AnyAsync(x=>x.PublicId==tenant,ct)) return Results.NotFound();
        var row=await db.Assets.AsNoTracking().SingleOrDefaultAsync(x=>x.TenantId==tenant && x.Id==asset && x.Status=="Ready",ct);
        if (row is null) return Results.NotFound();
        var manage=await permissions.AllowsAsync(user,tenant,TenantPermissions.MediaUpload,null,ct);
        if (!manage)
        {
            var centers=access.Centers(user,tenant);
            var ids=await centers.Select(x=>x.PublicId).ToListAsync(ct);
            var now=DateTimeOffset.UtcNow;
            if (!await library.Contents.AnyAsync(x=>x.TenantId==tenant && x.Id==row.ContentId && x.Status=="Published" &&
                !library.RegionalRights.Any(g=>g.TenantId==tenant && g.ContentId==x.Id) &&
                library.Publications.Any(p=>p.TenantId==tenant && p.ContentId==x.Id && ids.Contains(p.CenterId) &&
                p.Enabled && p.StartUtc<=now && (p.EndUtc==null || p.EndUtc>now)),ct)) return Results.NotFound();
        }
        var variant=await db.Variants.AsNoTracking().SingleOrDefaultAsync(x=>x.TenantId==tenant && x.AssetId==asset && x.Format==format,ct);
        if (variant is null) return Results.NotFound();
        if(!await StorageRegionPolicy.AllowsAsync(db,tenant,variant.StorageLocationCode,ct))return Results.NotFound();
        var (storage,options)=router.Resolve(variant.StorageLocationCode);
        var prefix=$"tenants/{tenant:D}/assets/{asset:D}/previews/{variant.Id:D}/";
        var file=string.Equals(format, "Thumbnail", StringComparison.Ordinal)?"thumbnail.jpg":"waveform.png";
        if (!string.Equals(variant.ObjectPrefix, prefix, StringComparison.Ordinal) || !string.Equals(variant.ManifestName, file, StringComparison.Ordinal)) return Results.NotFound();
        http.Response.Headers.CacheControl="private, no-store";
        return Results.Ok(new { url=await storage.GetPreSignedURLAsync(new GetPreSignedUrlRequest
        { BucketName=options.Bucket,Key=prefix+file,Verb=HttpVerb.GET,Expires=DateTime.UtcNow.AddMinutes(2) }),expiresInSeconds=120 });
    }
}
