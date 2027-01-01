using System.Security.Claims;
using Amazon.S3;
using Amazon.S3.Model;
using Kian.InternetRadio.Api.Platform.Infrastructure;
using Kian.InternetRadio.Api.Tenancy;
using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Api.Platform;

public static class MediaCoverEndpoints
{
    public static void Map(WebApplication app)
    {
        var g = app.MapGroup("/api/v1/tenants/{tenant:guid}/media-assets/contents/{content:guid}/cover")
            .RequireAuthorization().RequireRateLimiting("tenant-api");
        g.MapPut("/", Set);
        g.MapGet("/", Read);
    }

    public sealed record CoverRequest(Guid? AssetId, byte[]? RowVersion);

    private static async Task<IResult> Set(Guid tenant, Guid content, CoverRequest input, MediaAssetDbContext db,
        LibraryDbContext library, TenantPermissionService permissions, ClaimsPrincipal user, CancellationToken ct)
    {
        if (!await permissions.AllowsAsync(user,tenant,TenantPermissions.ContentEdit,null,ct)) return Results.NotFound();
        if (!await library.Contents.AnyAsync(x=>x.TenantId==tenant && x.Id==content && x.Status!="Archived",ct))
            return Results.NotFound();
        await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
        var row=await db.Covers.SingleOrDefaultAsync(x=>x.TenantId==tenant && x.ContentId==content,ct);
        if (row is null ? input.RowVersion is not null : input.RowVersion is null || !row.RowVersion.SequenceEqual(input.RowVersion))
            return Results.Conflict();
        if (input.AssetId is Guid asset)
        {
            if (!await db.Assets.AnyAsync(x=>x.TenantId==tenant && x.ContentId==content && x.Id==asset &&
                x.Status=="Ready" && (x.ContentType=="image/jpeg" || x.ContentType=="image/png" || x.ContentType=="image/webp"),ct))
                return Results.BadRequest("Select a validated image belonging to this content.");
            if (row is null)
            {
                row=new MediaCover { TenantId=tenant,ContentId=content,AssetId=asset };
                db.Covers.Add(row);
            }
            else row.AssetId=asset;
        }
        else if (row is not null) db.Covers.Remove(row);
        try { await db.SaveChangesAsync(ct); await tx.CommitAsync(ct); }
        catch (DbUpdateConcurrencyException) { return Results.Conflict(); }
        return Results.Ok(new { assetId=input.AssetId,rowVersion=input.AssetId.HasValue?row?.RowVersion:null });
    }

    private static async Task<IResult> Read(Guid tenant, Guid content, MediaAssetDbContext db, LibraryDbContext library,
        TenantAccess access, TenantPermissionService permissions, ClaimsPrincipal user, MediaStorageRouter router, HttpContext http, CancellationToken ct)
    {
        var item=await library.Contents.AsNoTracking().SingleOrDefaultAsync(x=>x.TenantId==tenant && x.Id==content,ct);
        if (item is null || !await access.Companies(user).AnyAsync(x=>x.PublicId==tenant,ct)) return Results.NotFound();
        var manage=await permissions.AllowsAsync(user,tenant,TenantPermissions.ContentEdit,null,ct);
        if (!manage)
        {
            var ids=await access.Centers(user,tenant).Select(x=>x.PublicId).ToListAsync(ct);
            var now=DateTimeOffset.UtcNow;
            if (await library.RegionalRights.AnyAsync(g=>g.TenantId==tenant && g.ContentId==content,ct) || !string.Equals(item.Status, "Published", StringComparison.Ordinal) || !await library.Publications.AnyAsync(p=>p.TenantId==tenant &&
                p.ContentId==content && ids.Contains(p.CenterId) && p.Enabled && p.StartUtc<=now &&
                (p.EndUtc==null || p.EndUtc>now),ct)) return Results.NotFound();
        }
        var cover=await db.Covers.AsNoTracking().SingleOrDefaultAsync(x=>x.TenantId==tenant && x.ContentId==content,ct);
        string? key=null;
        var location="primary";
        var source="Default";
        if (cover is not null)
        {
            var image=await db.Assets.AsNoTracking().SingleOrDefaultAsync(x=>x.TenantId==tenant &&
                x.ContentId==content && x.Id==cover.AssetId && x.Status=="Ready" &&
                (x.ContentType=="image/jpeg" || x.ContentType=="image/png" || x.ContentType=="image/webp"),ct);
            if (image is not null && string.Equals(image.StorageKey, MultipartMediaStore.Key(tenant,image.Id), StringComparison.Ordinal))
            { key=image.StorageKey; location=image.StorageLocationCode; source="Custom"; }
        }
        if (key is null)
        {
            var format=string.Equals(item.MediaKind, "Audio", StringComparison.Ordinal)?"Waveform":"Thumbnail";
            var preview=await (from v in db.Variants.AsNoTracking()
                join a in db.Assets.AsNoTracking() on new { v.TenantId,Id=v.AssetId } equals new { a.TenantId,a.Id }
                where v.TenantId==tenant && a.ContentId==content && a.Status=="Ready" && v.Format==format
                orderby a.CreatedUtc,a.Id select v).FirstOrDefaultAsync(ct);
            if (preview is not null)
            {
                var prefix=$"tenants/{tenant:D}/assets/{preview.AssetId:D}/previews/{preview.Id:D}/";
                var name=string.Equals(format, "Waveform", StringComparison.Ordinal)?"waveform.png":"thumbnail.jpg";
                if (string.Equals(preview.ObjectPrefix, prefix, StringComparison.Ordinal) && string.Equals(preview.ManifestName, name, StringComparison.Ordinal))
                { key=prefix+name; location=preview.StorageLocationCode; source=format; }
            }
        }
        http.Response.Headers.CacheControl="private, no-store";
        if(key is not null && !await StorageRegionPolicy.AllowsAsync(db,tenant,location,ct))return Results.NotFound();
        var (storage,options)=router.Resolve(location);
        var url=key is null?null:await storage.GetPreSignedURLAsync(new GetPreSignedUrlRequest
        { BucketName=options.Bucket,Key=key,Verb=HttpVerb.GET,Expires=DateTime.UtcNow.AddMinutes(2) });
        return Results.Ok(new { source,url,expiresInSeconds=key is null?0:120,
            assetId=manage?cover?.AssetId:null,rowVersion=manage?cover?.RowVersion:null });
    }
}
