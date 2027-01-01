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
        g.MapGet("",List);
        g.MapPost("/{job:guid}/cancel",Cancel);
        g.MapPost("/{job:guid}/retry",Retry);
        g.MapPost("/{job:guid}/cleanup",RequestCleanup);
        g.MapGet("/{job:guid}/audit",Audit);
        g.MapGet("/{job:guid}",Read);
        g.MapPost("/{job:guid}/advance",Advance);
    }
    public sealed record CreateRequest(Guid RequestId,Guid AssetId,string ProviderCode,string Scheme,bool Widevine,bool PlayReady,bool FairPlay);
    private static long Actor(ClaimsPrincipal user)=>long.TryParse(user.FindFirst(ClaimTypes.NameIdentifier)?.Value, System.Globalization.CultureInfo.InvariantCulture,out var id)?id:0;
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
            (input.FairPlay && !string.Equals(input.Scheme, "cbcs", StringComparison.Ordinal))) return Results.BadRequest();
        if(!Enabled(config,input.ProviderCode)) return Results.StatusCode(503);
        var asset=await media.Assets.AsNoTracking().SingleOrDefaultAsync(x=>x.TenantId==tenant && x.Id==input.AssetId &&
            x.Status=="Ready" && (x.ContentType.StartsWith("audio/") || x.ContentType.StartsWith("video/")),ct);
        if(asset is null || asset.Sha256 is not {Length:64} || !asset.Sha256.All(char.IsAsciiHexDigit) ||
            !await db.Contents.AnyAsync(x=>x.TenantId==tenant && x.Id==asset.ContentId,ct)) return Results.Conflict();
        await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
        var existing=await db.DrmPackagingJobs.AsNoTracking().SingleOrDefaultAsync(x=>x.TenantId==tenant && x.RequestId==input.RequestId,ct);
        if(existing is not null)
        {
            if(existing.AssetId!=input.AssetId || !string.Equals(existing.ProviderCode, input.ProviderCode, StringComparison.Ordinal) || !string.Equals(existing.Scheme, input.Scheme, StringComparison.Ordinal) ||
                existing.Widevine!=input.Widevine || existing.PlayReady!=input.PlayReady || existing.FairPlay!=input.FairPlay ||
                !string.Equals(existing.SourceSha256,asset.Sha256,StringComparison.OrdinalIgnoreCase)) return Results.Conflict();
            return Results.Ok(existing);
        }
        if(await db.DrmPackagingJobs.CountAsync(x=>x.TenantId==tenant && (x.Status=="Queued" || x.Status=="Processing"),ct)>=20)
            return Results.StatusCode(429);
        var now=DateTimeOffset.UtcNow;
        var row=new DrmPackagingJob{TenantId=tenant,RequestId=input.RequestId,ContentId=asset.ContentId,AssetId=asset.Id,
            ProviderCode=input.ProviderCode,SourceSha256=asset.Sha256.ToUpperInvariant(),Scheme=input.Scheme,
            Widevine=input.Widevine,PlayReady=input.PlayReady,FairPlay=input.FairPlay,CreatedBy=actor,CreatedUtc=now,UpdatedUtc=now,DeadlineUtc=now.AddHours(24)};
        db.DrmPackagingJobs.Add(row); db.DrmPackagingAudits.Add(DrmPackagingAudit.Create(row,"Created",actor)); await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
        return Results.Created($"/api/v1/tenants/{tenant:D}/drm/packaging/jobs/{row.Id:D}",row);
    }
    private static async Task<IResult> Read(Guid tenant,Guid job,LibraryDbContext db,TenantAccess access,ClaimsPrincipal user,CancellationToken ct)
    {
        if(!await Allowed(access,user,tenant,ct)) return Results.NotFound();
        var row=await db.DrmPackagingJobs.AsNoTracking().SingleOrDefaultAsync(x=>x.TenantId==tenant && x.Id==job,ct);
        return row is null?Results.NotFound():Results.Ok(row);
    }
    private static async Task<IResult> Advance(Guid tenant,Guid job,LibraryDbContext db,TenantAccess access,
        ClaimsPrincipal user,DrmPackagingProcessor processor,CancellationToken ct)
    {
        if(!await Allowed(access,user,tenant,ct) || Actor(user)<=0) return Results.NotFound();
        var row=await db.DrmPackagingJobs.AsNoTracking().SingleOrDefaultAsync(x=>x.TenantId==tenant && x.Id==job,ct);
        if(row is null) return Results.NotFound();
        if(row.Status is "Completed" or "Failed" or "Cancelled") return Results.Ok(row);
        var status=await processor.RunAsync(tenant,job,ct,()=>Allowed(access,user,tenant,ct));
        if(status!=200) return Results.StatusCode(status);
        return Results.Ok(await db.DrmPackagingJobs.AsNoTracking().SingleAsync(x=>x.TenantId==tenant && x.Id==job,ct));
    }

    private static async Task<IResult> List(Guid tenant,LibraryDbContext db,TenantAccess access,ClaimsPrincipal user,
        CancellationToken ct,string? status=null,int page=1,int size=25)
    {
        if(!await Allowed(access,user,tenant,ct)) return Results.NotFound();
        if(page is <1 or >100000 || size is <1 or >100 ||
            (status is not null && status is not ("Queued" or "Processing" or "Completed" or "Failed" or "Cancelled"))) return Results.BadRequest();
        return Results.Ok(await db.DrmPackagingJobs.AsNoTracking().Where(x=>x.TenantId==tenant && (status==null || x.Status==status))
            .OrderByDescending(x=>x.CreatedUtc).ThenBy(x=>x.Id).Skip((page-1)*size).Take(size).ToListAsync(ct));
    }
    public sealed record ChangeRequest(byte[] RowVersion);
    private static async Task<IResult> Cancel(Guid tenant,Guid job,ChangeRequest input,LibraryDbContext db,
        TenantAccess access,ClaimsPrincipal user,CancellationToken ct)
    {
        var actor=Actor(user);
        if(actor<=0 || !await Allowed(access,user,tenant,ct)) return Results.NotFound();
        var row=await db.DrmPackagingJobs.SingleOrDefaultAsync(x=>x.TenantId==tenant && x.Id==job,ct);
        if(row is null) return Results.NotFound();
        if(input.RowVersion is null || !row.RowVersion.SequenceEqual(input.RowVersion) ||
            row.Status is not ("Queued" or "Processing")) return Results.Conflict();
        row.Status="Cancelled"; row.LeaseId=null; row.LeaseUntilUtc=null; row.NextAttemptUtc=null;
        row.UpdatedUtc=DateTimeOffset.UtcNow; row.FailureCode=null;
        row.CleanupStatus="Pending"; row.CleanupNextUtc=row.UpdatedUtc.AddMinutes(2);
        db.DrmPackagingAudits.Add(DrmPackagingAudit.Create(row,"Cancelled",actor));
        try { await db.SaveChangesAsync(ct); } catch(DbUpdateConcurrencyException) { return Results.Conflict(); }
        return Results.Ok(row);
    }
    private static async Task<IResult> Retry(Guid tenant,Guid job,ChangeRequest input,LibraryDbContext db,MediaAssetDbContext media,
        TenantAccess access,ClaimsPrincipal user,IConfiguration config,CancellationToken ct)
    {
        var actor=Actor(user);
        if(actor<=0 || !await Allowed(access,user,tenant,ct)) return Results.NotFound();
        await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
        var row=await db.DrmPackagingJobs.SingleOrDefaultAsync(x=>x.TenantId==tenant && x.Id==job,ct);
        if(row is null) return Results.NotFound();
        if(input.RowVersion is null || !row.RowVersion.SequenceEqual(input.RowVersion) || !string.Equals(row.Status, "Failed", StringComparison.Ordinal) ||
            !string.Equals(row.FailureCode, "RetryExhausted", StringComparison.Ordinal) || row.RetryCount>=3 || row.CleanupStatus!=null) return Results.Conflict();
        if(!Enabled(config,row.ProviderCode)) return Results.StatusCode(503);
        if(!await media.Assets.AnyAsync(x=>x.TenantId==tenant && x.Id==row.AssetId && x.ContentId==row.ContentId &&
            x.Status=="Ready" && x.Sha256==row.SourceSha256,ct)) return Results.Conflict();
        if(await db.DrmPackagingJobs.CountAsync(x=>x.TenantId==tenant && (x.Status=="Queued" || x.Status=="Processing"),ct)>=20)
            return Results.StatusCode(429);
        row.Status="Queued"; row.RetryCount++; row.ConsecutiveFailures=0; row.FailureCode=null;
        row.NextAttemptUtc=null; row.LeaseId=null; row.LeaseUntilUtc=null; row.UpdatedUtc=DateTimeOffset.UtcNow;
        row.DeadlineUtc=row.UpdatedUtc.AddHours(24);
        db.DrmPackagingAudits.Add(DrmPackagingAudit.Create(row,"Retried",actor));
        try { await db.SaveChangesAsync(ct); await tx.CommitAsync(ct); } catch(DbUpdateConcurrencyException) { return Results.Conflict(); }
        return Results.Ok(row);
    }
    private static async Task<IResult> Audit(Guid tenant,Guid job,LibraryDbContext db,TenantAccess access,ClaimsPrincipal user,
        CancellationToken ct,int page=1,int size=25)
    {
        if(!await Allowed(access,user,tenant,ct)) return Results.NotFound();
        if(page is <1 or >100000 || size is <1 or >100) return Results.BadRequest();
        if(!await db.DrmPackagingJobs.AnyAsync(x=>x.TenantId==tenant && x.Id==job,ct)) return Results.NotFound();
        return Results.Ok(await db.DrmPackagingAudits.AsNoTracking().Where(x=>x.TenantId==tenant && x.JobId==job)
            .OrderByDescending(x=>x.CreatedUtc).ThenBy(x=>x.Id).Skip((page-1)*size).Take(size).ToListAsync(ct));
    }

    private static async Task<IResult> RequestCleanup(Guid tenant,Guid job,ChangeRequest input,LibraryDbContext db,
        TenantAccess access,ClaimsPrincipal user,CancellationToken ct)
    {
        var actor=Actor(user);
        if(actor<=0 || !await Allowed(access,user,tenant,ct)) return Results.NotFound();
        var row=await db.DrmPackagingJobs.SingleOrDefaultAsync(x=>x.TenantId==tenant && x.Id==job,ct);
        if(row is null) return Results.NotFound();
        if(input.RowVersion is null || !row.RowVersion.SequenceEqual(input.RowVersion) ||
            row.PackageId!=null || row.Status is not ("Failed" or "Cancelled") ||
            row.CleanupStatus is not (null or "Attention") ||
            string.Equals(row.FailureCode, "DuplicatePackage", StringComparison.Ordinal)) return Results.Conflict();
        row.CleanupStatus="Pending"; row.CleanupAttempts=0;
        row.CleanupNextUtc=DateTimeOffset.UtcNow.AddMinutes(2);
        db.DrmPackagingAudits.Add(DrmPackagingAudit.Create(row,"CleanupRequested",actor));
        try { await db.SaveChangesAsync(ct); } catch(DbUpdateConcurrencyException) { return Results.Conflict(); }
        return Results.Ok(row);
    }
}
