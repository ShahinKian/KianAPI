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
    }
    public sealed record Request(Guid RequestId,Guid PackageId,byte[] RowVersion);
    private static Task<bool> Allowed(TenantAccess access,ClaimsPrincipal user,Guid tenant,CancellationToken ct)=>
        access.Companies(user,true).AnyAsync(x=>x.PublicId==tenant,ct);
    private static async Task<IResult> Create(Guid tenant,Request input,LibraryDbContext db,TenantAccess access,
        ClaimsPrincipal user,IConfiguration config,CancellationToken ct)
    {
        if(!await Allowed(access,user,tenant,ct)) return Results.NotFound();
        if(!long.TryParse(user.FindFirst(ClaimTypes.NameIdentifier)?.Value,out var actor) || actor<=0 ||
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
        db.DrmVerificationJobs.Add(job); await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
        return Results.Accepted($"/api/v1/tenants/{tenant:D}/drm/verification/jobs/{job.Id:D}",job);
    }
    private static async Task<IResult> Read(Guid tenant,Guid job,LibraryDbContext db,TenantAccess access,ClaimsPrincipal user,CancellationToken ct)
    {
        if(!await Allowed(access,user,tenant,ct)) return Results.NotFound();
        var row=await db.DrmVerificationJobs.AsNoTracking().SingleOrDefaultAsync(x=>x.TenantId==tenant && x.Id==job,ct);
        return row is null?Results.NotFound():Results.Ok(row);
    }
}
