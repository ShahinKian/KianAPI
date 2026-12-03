using System.Security.Claims;
using Kian.InternetRadio.Api.Tenancy;
using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Api.Platform;

public static class MediaRetentionEndpoints
{
    public static void Map(WebApplication app)
    {
        var g=app.MapGroup("/api/v1/tenants/{tenant:guid}/media-retention")
            .RequireAuthorization("PlatformAdmin").RequireRateLimiting("tenant-api");
        g.MapGet("/",Read);
        g.MapPut("/",Save);
        g.MapGet("/retired-candidates",Retired);
        g.MapGet("/archive-candidates",Archive);
    }
    private static Task<bool> Allowed(TenantAccess access,ClaimsPrincipal user,Guid tenant,CancellationToken ct)=>
        access.Companies(user).AnyAsync(x=>x.PublicId==tenant,ct);
    private static async Task<IResult> Read(Guid tenant,MediaAssetDbContext db,TenantAccess access,ClaimsPrincipal user,CancellationToken ct)
    {
        if(!await Allowed(access,user,tenant,ct)) return Results.NotFound();
        return Results.Ok(await db.RetentionPolicies.AsNoTracking().SingleOrDefaultAsync(x=>x.TenantId==tenant,ct)
            ??new MediaRetentionPolicy { TenantId=tenant });
    }
    public sealed record Request(int RetiredVariantDays,int ArchiveCandidateDays,byte[]? RowVersion);
    private static async Task<IResult> Save(Guid tenant,Request input,MediaAssetDbContext db,TenantAccess access,ClaimsPrincipal user,CancellationToken ct)
    {
        if(!await Allowed(access,user,tenant,ct)) return Results.NotFound();
        if(input.RetiredVariantDays is <7 or >3650 || input.ArchiveCandidateDays is <30 or >3650) return Results.BadRequest();
        await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
        var row=await db.RetentionPolicies.SingleOrDefaultAsync(x=>x.TenantId==tenant,ct);
        if(row is null ? input.RowVersion is not null : input.RowVersion is null || !row.RowVersion.SequenceEqual(input.RowVersion)) return Results.Conflict();
        if(row is null) { row=new MediaRetentionPolicy { TenantId=tenant }; db.RetentionPolicies.Add(row); }
        row.RetiredVariantDays=input.RetiredVariantDays; row.ArchiveCandidateDays=input.ArchiveCandidateDays;
        await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
        return Results.Ok(row);
    }
    private static async Task<IResult> Retired(Guid tenant,MediaAssetDbContext db,TenantAccess access,ClaimsPrincipal user,CancellationToken ct,int page=1,int size=25)
    {
        if(!await Allowed(access,user,tenant,ct)) return Results.NotFound();
        if(page is <1 or >100000 || size is <1 or >100) return Results.BadRequest();
        var policy=await db.RetentionPolicies.AsNoTracking().SingleOrDefaultAsync(x=>x.TenantId==tenant,ct);
        var cutoff=DateTimeOffset.UtcNow.AddDays(-(policy?.RetiredVariantDays??30));
        return Results.Ok(await db.Variants.AsNoTracking().Where(x=>x.TenantId==tenant && !x.IsActive && x.RetiredUtc<=cutoff)
            .OrderBy(x=>x.RetiredUtc).ThenBy(x=>x.Id).Skip((page-1)*size).Take(size)
            .Select(x=>new { x.Id,x.AssetId,x.Format,x.StorageLocationCode,x.SizeBytes,x.RetiredUtc }).ToListAsync(ct));
    }
    private static async Task<IResult> Archive(Guid tenant,MediaAssetDbContext db,LibraryDbContext library,TenantAccess access,ClaimsPrincipal user,CancellationToken ct,int page=1,int size=25)
    {
        if(!await Allowed(access,user,tenant,ct)) return Results.NotFound();
        if(page is <1 or >100000 || size is <1 or >100) return Results.BadRequest();
        var policy=await db.RetentionPolicies.AsNoTracking().SingleOrDefaultAsync(x=>x.TenantId==tenant,ct);
        var cutoff=DateTimeOffset.UtcNow.AddDays(-(policy?.ArchiveCandidateDays??365));
        var candidates=await db.Assets.AsNoTracking().Where(x=>x.TenantId==tenant && x.Status=="Ready" &&
            x.CreatedUtc<=cutoff && !x.ReprocessRequested && x.ProcessingLeaseId==null)
            .OrderBy(x=>x.CreatedUtc).ThenBy(x=>x.Id).Skip((page-1)*size).Take(size).ToListAsync(ct);
        var ids=candidates.Select(x=>x.ContentId).Distinct().ToArray();
        var candidateAssets=candidates.Select(a=>a.Id).ToArray();
        var replicated=await db.Replicas.AsNoTracking().Where(x=>x.TenantId==tenant && x.Status=="Verified" &&
            candidateAssets.Contains(x.AssetId)).Select(x=>x.AssetId).Distinct().ToListAsync(ct);
        var archived=await library.Contents.Where(x=>x.TenantId==tenant && ids.Contains(x.Id) && x.Status=="Archived")
            .Select(x=>x.Id).ToListAsync(ct);
        return Results.Ok(candidates.Where(x=>archived.Contains(x.ContentId)).Select(x=>new
            { x.Id,x.ContentId,x.StorageLocationCode,x.SizeBytes,x.CreatedUtc,hasVerifiedReplica=replicated.Contains(x.Id) }));
    }
}
