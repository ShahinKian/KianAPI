using System.Security.Claims;
using Kian.InternetRadio.Api.Platform.Infrastructure;
using Kian.InternetRadio.Api.Tenancy;
using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Api.Platform;

public static class DrmPackagingEndpoints
{
    public static void Map(RouteGroupBuilder group)
    {
        var g=group.MapGroup("/packaging/jobs").RequireAuthorization("PlatformAdmin");
        g.MapPost("",Create);
        g.MapGet("/{job:guid}",Read);
        g.MapPost("/{job:guid}/advance",Advance);
    }
    public sealed record CreateRequest(Guid RequestId,Guid AssetId,string ProviderCode,string Scheme,bool Widevine,bool PlayReady,bool FairPlay);
    private static long Actor(ClaimsPrincipal user)=>long.TryParse(user.FindFirst(ClaimTypes.NameIdentifier)?.Value,out var id)?id:0;
    private static Task<bool> Allowed(TenantAccess access,ClaimsPrincipal user,Guid tenant,CancellationToken ct)=>
        access.Companies(user,true).AnyAsync(x=>x.PublicId==tenant,ct);
    private static bool Enabled(IConfiguration config,string code)=>DrmProtection.ValidCode(code) &&
        config.GetValue<bool>("MediaProtection:Drm:PackagingEnabled") &&
        config.GetValue<bool>($"MediaProtection:Drm:Providers:{code}:Enabled");
    private static async Task<IResult> Create(Guid tenant,CreateRequest input,LibraryDbContext db,MediaAssetDbContext media,
        TenantAccess access,ClaimsPrincipal user,IConfiguration config,CancellationToken ct)
    {
        if(!await Allowed(access,user,tenant,ct)) return Results.NotFound();
        var actor=Actor(user);
        if(actor<=0 || input.RequestId==Guid.Empty || input.AssetId==Guid.Empty || !DrmProtection.ValidCode(input.ProviderCode) ||
            input.Scheme is not ("cenc" or "cbcs") || !(input.Widevine || input.PlayReady || input.FairPlay) ||
            (input.FairPlay && input.Scheme!="cbcs")) return Results.BadRequest();
        if(!Enabled(config,input.ProviderCode)) return Results.StatusCode(503);
        var asset=await media.Assets.AsNoTracking().SingleOrDefaultAsync(x=>x.TenantId==tenant && x.Id==input.AssetId &&
            x.Status=="Ready" && (x.ContentType.StartsWith("audio/") || x.ContentType.StartsWith("video/")),ct);
        if(asset is null || asset.Sha256 is not {Length:64} || !asset.Sha256.All(char.IsAsciiHexDigit) ||
            !await db.Contents.AnyAsync(x=>x.TenantId==tenant && x.Id==asset.ContentId,ct)) return Results.Conflict();
        await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
        var existing=await db.DrmPackagingJobs.AsNoTracking().SingleOrDefaultAsync(x=>x.TenantId==tenant && x.RequestId==input.RequestId,ct);
        if(existing is not null)
        {
            if(existing.AssetId!=input.AssetId || existing.ProviderCode!=input.ProviderCode || existing.Scheme!=input.Scheme ||
                existing.Widevine!=input.Widevine || existing.PlayReady!=input.PlayReady || existing.FairPlay!=input.FairPlay ||
                !string.Equals(existing.SourceSha256,asset.Sha256,StringComparison.OrdinalIgnoreCase)) return Results.Conflict();
            return Results.Ok(existing);
        }
        if(await db.DrmPackagingJobs.CountAsync(x=>x.TenantId==tenant && (x.Status=="Queued" || x.Status=="Processing"),ct)>=20)
            return Results.StatusCode(429);
        var now=DateTimeOffset.UtcNow;
        var row=new DrmPackagingJob{TenantId=tenant,RequestId=input.RequestId,ContentId=asset.ContentId,AssetId=asset.Id,
            ProviderCode=input.ProviderCode,SourceSha256=asset.Sha256.ToUpperInvariant(),Scheme=input.Scheme,
            Widevine=input.Widevine,PlayReady=input.PlayReady,FairPlay=input.FairPlay,CreatedBy=actor,CreatedUtc=now,UpdatedUtc=now};
        db.DrmPackagingJobs.Add(row); await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
        return Results.Created($"/api/v1/tenants/{tenant:D}/drm/packaging/jobs/{row.Id:D}",row);
    }
    private static async Task<IResult> Read(Guid tenant,Guid job,LibraryDbContext db,TenantAccess access,ClaimsPrincipal user,CancellationToken ct)
    {
        if(!await Allowed(access,user,tenant,ct)) return Results.NotFound();
        var row=await db.DrmPackagingJobs.AsNoTracking().SingleOrDefaultAsync(x=>x.TenantId==tenant && x.Id==job,ct);
        return row is null?Results.NotFound():Results.Ok(row);
    }
    private static Task<bool> SourceCurrent(MediaAssetDbContext media,DrmPackagingJob row,CancellationToken ct)=>
        media.Assets.AnyAsync(x=>x.TenantId==row.TenantId && x.Id==row.AssetId && x.ContentId==row.ContentId &&
            x.Status=="Ready" && x.Sha256==row.SourceSha256,ct);
    private static async Task<IResult> Advance(Guid tenant,Guid job,LibraryDbContext db,MediaAssetDbContext media,TenantAccess access,
        ClaimsPrincipal user,IConfiguration config,IDrmLicenseProvider provider,CancellationToken ct)
    {
        if(!await Allowed(access,user,tenant,ct) || Actor(user)<=0) return Results.NotFound();
        var row=await db.DrmPackagingJobs.SingleOrDefaultAsync(x=>x.TenantId==tenant && x.Id==job,ct);
        if(row is null) return Results.NotFound();
        if(row.Status is "Completed" or "Failed") return Results.Ok(row);
        if(!Enabled(config,row.ProviderCode)) return Results.StatusCode(503);
        if(!await SourceCurrent(media,row,ct)) return Results.Conflict("Source changed.");
        DrmPackagingReceipt receipt;
        // The bridge must treat JobId as an idempotency key even during concurrent requests or ambiguous timeouts.
        try { receipt=await provider.PackageAsync(row,ct); }
        catch(Exception) when(!ct.IsCancellationRequested) { return Results.StatusCode(502); }
        if(!await SourceCurrent(media,row,ct) || !await Allowed(access,user,tenant,ct)) return Results.Conflict();
        await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
        if(receipt.Status=="Completed")
        {
            if(await db.DrmPackages.AnyAsync(x=>x.TenantId==tenant && x.ProviderCode==row.ProviderCode &&
                x.ProviderPackageRef==receipt.PackageRef,ct)) return Results.Conflict("Package reference already registered.");
            var package=new DrmPackage{TenantId=tenant,ContentId=row.ContentId,AssetId=row.AssetId,ProviderCode=row.ProviderCode,
                ProviderPackageRef=receipt.PackageRef!,Scheme=row.Scheme,Widevine=row.Widevine,PlayReady=row.PlayReady,FairPlay=row.FairPlay,
                CreatedBy=row.CreatedBy,CreatedUtc=DateTimeOffset.UtcNow,Status="Pending"};
            db.DrmPackages.Add(package); row.PackageId=package.Id;
        }
        row.Status=receipt.Status; row.UpdatedUtc=DateTimeOffset.UtcNow;
        try { await db.SaveChangesAsync(ct); await tx.CommitAsync(ct); }
        catch(DbUpdateConcurrencyException) { return Results.Conflict("Job changed; reload status."); }
        return Results.Ok(row);
    }
}
