#nullable enable
using System.Security.Claims;
using Kian.InternetRadio.Api.Tenancy;
using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;
namespace Kian.InternetRadio.Api.Platform;
public static class DrmVerificationEndpoints
{
    public static void Map(RouteGroupBuilder group)
    {
        var g=group.MapGroup("/verification/jobs").RequireAuthorization("PlatformAdmin");
        g.MapPost("",Create); g.MapGet("/{job:guid}",Read);
        g.MapPost("/{job:guid}/cancel",Cancel); g.MapGet("/{job:guid}/audit",Audit);
        g.MapGet("",List); g.MapPost("/{job:guid}/retry",Retry);
    }
    public sealed record Request(Guid RequestId,Guid PackageId,byte[] RowVersion);
    private static Task<bool> Allowed(TenantAccess access,ClaimsPrincipal user,Guid tenant,CancellationToken ct)=>
        access.Companies(user,true).AnyAsync(x=>x.PublicId==tenant,ct);
    private static async Task<IResult> Create(Guid tenant,Request input,LibraryDbContext db,TenantAccess access,
        ClaimsPrincipal user,IConfiguration config,CancellationToken ct)
    {
        if(!await Allowed(access,user,tenant,ct)) return Results.NotFound();
        if(!long.TryParse(user.FindFirst(ClaimTypes.NameIdentifier)?.Value, System.Globalization.CultureInfo.InvariantCulture,out var actor) || actor<=0 ||
            input.RequestId==Guid.Empty || input.PackageId==Guid.Empty || input.RowVersion is not {Length:8}) return Results.BadRequest();
        if(!config.GetValue<bool>("MediaProtection:Drm:VerificationQueueEnabled")) return Results.StatusCode(503);
        await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
        var existing=await db.DrmVerificationJobs.AsNoTracking().SingleOrDefaultAsync(x=>x.TenantId==tenant && x.RequestId==input.RequestId,ct);
        if(existing is not null) return existing.PackageId==input.PackageId && existing.PackageVersion.SequenceEqual(input.RowVersion)?
            Results.Ok(existing):Results.Conflict();
        var package=await db.DrmPackages.AsNoTracking().SingleOrDefaultAsync(x=>x.TenantId==tenant && x.Id==input.PackageId,ct);
        if(package is null) return Results.NotFound();
        if(package.Status is not ("Pending" or "Verified") || !package.RowVersion.SequenceEqual(input.RowVersion)) return Results.Conflict();
        if(await db.DrmVerificationJobs.AnyAsync(x=>x.TenantId==tenant && x.PackageId==package.Id &&
            (x.Status=="Queued" || x.Status=="Processing"),ct)) return Results.Conflict();
        if(await db.DrmVerificationJobs.CountAsync(x=>x.TenantId==tenant && (x.Status=="Queued" || x.Status=="Processing"),ct)>=10)
            return Results.StatusCode(429);
        var now=DateTimeOffset.UtcNow;
        var job=new DrmVerificationJob{TenantId=tenant,PackageId=package.Id,RequestId=input.RequestId,
            PackageVersion=package.RowVersion,ActorId=actor,CreatedUtc=now,UpdatedUtc=now};
        db.DrmVerificationJobs.Add(job); db.DrmVerificationAudits.Add(DrmVerificationAudit.Create(job,"Queued",actor)); await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
        return Results.Accepted($"/api/v1/tenants/{tenant:D}/drm/verification/jobs/{job.Id:D}",job);
    }
    private static async Task<IResult> Read(Guid tenant,Guid job,LibraryDbContext db,TenantAccess access,ClaimsPrincipal user,CancellationToken ct)
    {
        if(!await Allowed(access,user,tenant,ct)) return Results.NotFound();
        var row=await db.DrmVerificationJobs.AsNoTracking().SingleOrDefaultAsync(x=>x.TenantId==tenant && x.Id==job,ct);
        return row is null?Results.NotFound():Results.Ok(row);
    }

    public sealed record VersionRequest(byte[] RowVersion);
    public sealed record RetryRequest(Guid RequestId,byte[] RowVersion);
    private static long Actor(ClaimsPrincipal user)=>long.TryParse(user.FindFirst(ClaimTypes.NameIdentifier)?.Value, System.Globalization.CultureInfo.InvariantCulture,out var id)?id:0;
    private static async Task<IResult> List(Guid tenant,LibraryDbContext db,TenantAccess access,ClaimsPrincipal user,
        CancellationToken ct,int page=1,int size=25)
    {
        if(!await Allowed(access,user,tenant,ct)) return Results.NotFound();
        if(page is <1 or >100000 || size is <1 or >100) return Results.BadRequest();
        return Results.Ok(await db.DrmVerificationJobs.AsNoTracking().Where(x=>x.TenantId==tenant)
            .OrderByDescending(x=>x.CreatedUtc).ThenBy(x=>x.Id).Skip((page-1)*size).Take(size).ToListAsync(ct));
    }
    private static async Task<IResult> Audit(Guid tenant,Guid job,LibraryDbContext db,TenantAccess access,ClaimsPrincipal user,
        CancellationToken ct,int page=1,int size=25)
    {
        if(!await Allowed(access,user,tenant,ct)) return Results.NotFound();
        if(page is <1 or >100000 || size is <1 or >100) return Results.BadRequest();
        if(!await db.DrmVerificationJobs.AnyAsync(x=>x.TenantId==tenant && x.Id==job,ct)) return Results.NotFound();
        return Results.Ok(await db.DrmVerificationAudits.AsNoTracking().Where(x=>x.TenantId==tenant && x.JobId==job)
            .OrderByDescending(x=>x.CreatedUtc).ThenBy(x=>x.Id).Skip((page-1)*size).Take(size).ToListAsync(ct));
    }
    private static async Task<IResult> Cancel(Guid tenant,Guid job,VersionRequest input,LibraryDbContext db,TenantAccess access,
        ClaimsPrincipal user,CancellationToken ct)
    {
        if(!await Allowed(access,user,tenant,ct)) return Results.NotFound();
        var actor=Actor(user); if(actor<=0) return Results.Unauthorized();
        var row=await db.DrmVerificationJobs.SingleOrDefaultAsync(x=>x.TenantId==tenant && x.Id==job,ct);
        if(row is null) return Results.NotFound();
        if(row.Status is not ("Queued" or "Processing") || input.RowVersion is not {Length:8} ||
            !row.RowVersion.SequenceEqual(input.RowVersion)) return Results.Conflict();
        row.Status="Cancelled"; row.FailureCode="Cancelled"; row.LeaseId=null; row.LeaseUntilUtc=null;
        row.NextAttemptUtc=null; row.UpdatedUtc=DateTimeOffset.UtcNow;
        db.DrmVerificationAudits.Add(DrmVerificationAudit.Create(row,"Cancelled",actor));
        try { await db.SaveChangesAsync(ct); } catch(DbUpdateConcurrencyException) { return Results.Conflict(); }
        return Results.Ok(row);
    }
    private static async Task<IResult> Retry(Guid tenant,Guid job,RetryRequest input,LibraryDbContext db,TenantAccess access,
        ClaimsPrincipal user,IConfiguration config,CancellationToken ct)
    {
        if(!await Allowed(access,user,tenant,ct)) return Results.NotFound();
        var actor=Actor(user);
        if(actor<=0 || input.RequestId==Guid.Empty || input.RowVersion is not {Length:8}) return Results.BadRequest();
        if(!config.GetValue<bool>("MediaProtection:Drm:VerificationQueueEnabled")) return Results.StatusCode(503);
        await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
        var old=await db.DrmVerificationJobs.AsNoTracking().SingleOrDefaultAsync(x=>x.TenantId==tenant && x.Id==job,ct);
        if(old is null) return Results.NotFound();
        var existing=await db.DrmVerificationJobs.AsNoTracking().SingleOrDefaultAsync(x=>x.TenantId==tenant && x.RequestId==input.RequestId,ct);
        if(existing is not null) return existing.RetryOfJobId==job?Results.Ok(existing):Results.Conflict();
        if(old.Status is not ("Failed" or "Cancelled") || !old.RowVersion.SequenceEqual(input.RowVersion) || old.RetryDepth>=3)
            return Results.Conflict();
        var package=await db.DrmPackages.AsNoTracking().SingleOrDefaultAsync(x=>x.TenantId==tenant && x.Id==old.PackageId,ct);
        if(package is null || package.Status is not ("Pending" or "Verified") || !package.RowVersion.SequenceEqual(old.PackageVersion))
            return Results.Conflict("Package changed; submit a new verification request.");
        if(await db.DrmVerificationJobs.AnyAsync(x=>x.TenantId==tenant && x.PackageId==package.Id &&
            (x.Status=="Queued" || x.Status=="Processing" || x.RetryOfJobId==job),ct)) return Results.Conflict();
        if(await db.DrmVerificationJobs.CountAsync(x=>x.TenantId==tenant && (x.Status=="Queued" || x.Status=="Processing"),ct)>=10)
            return Results.StatusCode(429);
        var now=DateTimeOffset.UtcNow;
        var row=new DrmVerificationJob{TenantId=tenant,PackageId=package.Id,RequestId=input.RequestId,
            PackageVersion=package.RowVersion,ActorId=actor,CreatedUtc=now,UpdatedUtc=now,RetryOfJobId=job,RetryDepth=old.RetryDepth+1};
        db.DrmVerificationJobs.Add(row); db.DrmVerificationAudits.Add(DrmVerificationAudit.Create(row,"ManualRetry",actor));
        await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
        return Results.Accepted($"/api/v1/tenants/{tenant:D}/drm/verification/jobs/{row.Id:D}",row);
    }
}
