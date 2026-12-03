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
    public sealed record CaptionRequest(string Label,string Format,string Text,byte[]? RowVersion);
    private static async Task<IResult> Save(Guid tenant,Guid asset,string language,CaptionRequest input,
        MediaAssetDbContext db,LibraryDbContext library,TenantPermissionService permissions,MediaStorageQuota quota,
        ClaimsPrincipal user,CancellationToken ct)
    {
        if(!await permissions.AllowsAsync(user,tenant,TenantPermissions.ContentEdit,null,ct)) return Results.NotFound();
        language=language.ToLowerInvariant();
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
        var row=await db.Captions.SingleOrDefaultAsync(x=>x.TenantId==tenant && x.AssetId==asset && x.Language==language,ct);
        if(row is null ? input.RowVersion is not null : input.RowVersion is null || !row.RowVersion.SequenceEqual(input.RowVersion)) return Results.Conflict();
        var bytes=Encoding.UTF8.GetByteCount(vtt);
        var delta=bytes-(row?.SizeBytes??0);
        if(delta>0 && !await quota.CanReserveAsync(db,tenant,delta,limit,ct)) return Results.Conflict("Storage quota exceeded.");
        if(row is null)
        {
            if(await db.Captions.CountAsync(x=>x.TenantId==tenant && x.AssetId==asset,ct)>=8) return Results.Conflict("Caption limit reached.");
            row=new MediaCaption { TenantId=tenant,AssetId=asset,Language=language,CreatedUtc=DateTimeOffset.UtcNow };
            db.Captions.Add(row);
        }
        row.Label=input.Label.Trim(); row.WebVtt=vtt; row.SizeBytes=bytes;
        try { await db.SaveChangesAsync(ct); await tx.CommitAsync(ct); }
        catch(DbUpdateConcurrencyException) { return Results.Conflict(); }
        return Results.Ok(new { row.Id,row.Language,row.Label,row.RowVersion });
    }
    private static async Task<bool> CanRead(Guid tenant,Guid asset,Guid? sessionId,MediaAssetDbContext db,
        LibraryDbContext library,TenantAccess access,TenantPermissionService permissions,ClaimsPrincipal user,CancellationToken ct)
    {
        var row=await db.Assets.AsNoTracking().SingleOrDefaultAsync(x=>x.TenantId==tenant && x.Id==asset && x.Status=="Ready",ct);
        if(row is null) return false;
        if(await permissions.AllowsAsync(user,tenant,TenantPermissions.ContentEdit,null,ct)) return true;
        if(!sessionId.HasValue || !long.TryParse(user.FindFirst(ClaimTypes.NameIdentifier)?.Value,out var uid)) return false;
        var now=DateTimeOffset.UtcNow;
        var session=await library.PlaybackSessions.AsNoTracking().SingleOrDefaultAsync(x=>x.Id==sessionId.Value &&
            x.TenantId==tenant && x.AssetId==asset && x.ContentId==row.ContentId && x.UserId==uid &&
            x.EndedUtc==null && x.ExpiresUtc>now,ct);
        return session is not null && await access.Centers(user,tenant).AnyAsync(x=>x.PublicId==session.CenterId,ct) &&
            await PlaybackAccess.IsPublishedAsync(library,tenant,session.CenterId,row.ContentId,now,ct);
    }
    private static async Task<IResult> List(Guid tenant,Guid asset,MediaAssetDbContext db,LibraryDbContext library,
        TenantAccess access,TenantPermissionService permissions,ClaimsPrincipal user,CancellationToken ct,Guid? sessionId=null)
    {
        if(!await CanRead(tenant,asset,sessionId,db,library,access,permissions,user,ct)) return Results.NotFound();
        return Results.Ok(await db.Captions.AsNoTracking().Where(x=>x.TenantId==tenant && x.AssetId==asset)
            .OrderBy(x=>x.Language).Select(x=>new { x.Id,x.Language,x.Label,x.RowVersion }).ToListAsync(ct));
    }
    private static async Task<IResult> Read(Guid tenant,Guid asset,Guid caption,MediaAssetDbContext db,LibraryDbContext library,
        TenantAccess access,TenantPermissionService permissions,ClaimsPrincipal user,HttpContext http,CancellationToken ct,Guid? sessionId=null)
    {
        if(!await CanRead(tenant,asset,sessionId,db,library,access,permissions,user,ct)) return Results.NotFound();
        var vtt=await db.Captions.AsNoTracking().Where(x=>x.TenantId==tenant && x.AssetId==asset && x.Id==caption)
            .Select(x=>x.WebVtt).SingleOrDefaultAsync(ct);
        http.Response.Headers.CacheControl="private, no-store";
        return vtt is null?Results.NotFound():Results.Text(vtt,"text/vtt",Encoding.UTF8);
    }
}
