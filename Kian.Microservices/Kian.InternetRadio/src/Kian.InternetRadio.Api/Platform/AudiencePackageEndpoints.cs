#nullable enable
using System.Security.Claims;
using System.Text.Json;
using Kian.InternetRadio.Api.Tenancy;
using Kian.InternetRadio.DataAccess.Context;
using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Api.Platform;
public static class AudiencePackageEndpoints
{
    public static void Map(RouteGroupBuilder group)
    {
        group.MapGet("/audience/packages",List);
        group.MapGet("/audience/packages/{id:guid}",Read);
        group.MapPut("/audience/packages/{id:guid}",Save);
        group.MapGet("/audience/packages/{id:guid}/members",Members);
        group.MapGet("/audience/packages/{id:guid}/audit",Audit);
        group.MapPut("/audience/packages/{id:guid}/members/{actor:long}",Assign);
        group.MapGet("/me/audience-packages",Mine);
    }
    private static Task<bool> Allowed(TenantPermissionService permissions,ClaimsPrincipal user,Guid tenant,CancellationToken ct)=>
        permissions.AllowsAsync(user,tenant,TenantPermissions.ContentRightsManage,null,ct);
    public sealed record PackageRequest(string Name,bool Enabled,Guid[] ContentIds,byte[]? RowVersion);
    public sealed record MembershipRequest(DateTimeOffset StartsUtc,DateTimeOffset EndsUtc,bool Revoked,byte[]? RowVersion);
    private static bool ValidPage(int page,int size)=>page is >=1 and <=1000 && size is >=1 and <=100;
    private static async Task<IResult> List(Guid tenant,LibraryDbContext db,TenantPermissionService permissions,ClaimsPrincipal user,HttpContext http,CancellationToken ct,int page=1,int size=50)
    {
        http.Response.Headers.CacheControl="private, no-store";
        if(!await Allowed(permissions,user,tenant,ct))return Results.NotFound();
        if(!ValidPage(page,size))return Results.BadRequest();
        var rows=await db.AudiencePackages.AsNoTracking().Where(x=>x.TenantId==tenant)
            .OrderBy(x=>x.Name).ThenBy(x=>x.Id).Skip((page-1)*size).Take(size+1).ToListAsync(ct);
        return Results.Ok(new {page,size,hasMore=rows.Count>size,items=rows.Take(size)});
    }
    private static async Task<IResult> Read(Guid tenant,Guid id,LibraryDbContext db,TenantPermissionService permissions,ClaimsPrincipal user,HttpContext http,CancellationToken ct)
    {
        http.Response.Headers.CacheControl="private, no-store";
        if(!await Allowed(permissions,user,tenant,ct))return Results.NotFound();
        var row=await db.AudiencePackages.AsNoTracking().SingleOrDefaultAsync(x=>x.TenantId==tenant && x.Id==id,ct);
        if(row is null)return Results.NotFound();
        var ids=await db.AudiencePackageContents.AsNoTracking().Where(x=>x.TenantId==tenant && x.PackageId==id).OrderBy(x=>x.ContentId).Select(x=>x.ContentId).Take(200).ToListAsync(ct);
        return Results.Ok(new {row.Id,row.Name,row.Enabled,row.RowVersion,row.UpdatedUtc,contentIds=ids});
    }
    private static async Task<IResult> Save(Guid tenant,Guid id,PackageRequest input,LibraryDbContext db,TenantPermissionService permissions,ClaimsPrincipal user,HttpContext http,CancellationToken ct)
    {
        http.Response.Headers.CacheControl="private, no-store";
        var issuer=AudienceEntitlement.Actor(user);
        if(issuer<=0 || !await Allowed(permissions,user,tenant,ct))return Results.NotFound();
        if(id==Guid.Empty || string.IsNullOrWhiteSpace(input.Name) || input.Name.Length>200 ||
            input.ContentIds is null || input.ContentIds.Length>200 || input.ContentIds.Any(x=>x==Guid.Empty) ||
            input.ContentIds.Distinct().Count()!=input.ContentIds.Length ||
            (input.RowVersion is not null && input.RowVersion.Length!=8))return Results.BadRequest();
        await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
        var ids=input.ContentIds;
        if(await db.Rights.CountAsync(x=>x.TenantId==tenant && ids.Contains(x.ContentId),ct)!=ids.Length)return Results.NotFound();
        var row=await db.AudiencePackages.SingleOrDefaultAsync(x=>x.TenantId==tenant && x.Id==id,ct);
        var before=row is null?null:JsonSerializer.Serialize(new {row.Name,row.Enabled,
            ContentIds=await db.AudiencePackageContents.AsNoTracking().Where(x=>x.TenantId==tenant && x.PackageId==id)
                .OrderBy(x=>x.ContentId).Select(x=>x.ContentId).Take(200).ToArrayAsync(ct)});
        if(row is null)
        {
            if(input.RowVersion is not null)return Results.Conflict();
            if(await db.AudiencePackages.CountAsync(x=>x.TenantId==tenant,ct)>=1000)return Results.Conflict("Package limit reached.");
            row=new AudiencePackage{TenantId=tenant,Id=id};db.AudiencePackages.Add(row);
        }
        else if(input.RowVersion is null || !row.RowVersion.SequenceEqual(input.RowVersion))return Results.Conflict();
        row.Name=input.Name.Trim();row.Enabled=input.Enabled;row.ActorId=issuer;row.UpdatedUtc=DateTimeOffset.UtcNow;
        try
        {
            await db.AudiencePackageContents.Where(x=>x.TenantId==tenant && x.PackageId==id).ExecuteDeleteAsync(ct);
            await db.AudiencePackageContents.AddRangeAsync(ids.Select(x=>new AudiencePackageContent{TenantId=tenant,PackageId=id,ContentId=x}),ct);
            db.AudiencePackageAudits.Add(new AudiencePackageAudit{TenantId=tenant,PackageId=id,ActorId=issuer,
                Action=before is null?"Create":"Update",BeforeJson=before,AfterJson=JsonSerializer.Serialize(new {row.Name,row.Enabled,ContentIds=ids.OrderBy(x=>x).ToArray()}),CreatedUtc=DateTimeOffset.UtcNow});
            await db.SaveChangesAsync(ct);await tx.CommitAsync(ct);
        }
        catch(DbUpdateException){return Results.Conflict();}
        return Results.Ok(new {row.Id,row.Name,row.Enabled,row.RowVersion});
    }
    private static async Task<IResult> Members(Guid tenant,Guid id,LibraryDbContext db,TenantPermissionService permissions,ClaimsPrincipal user,HttpContext http,CancellationToken ct,long afterUserId=0,int size=50)
    {
        http.Response.Headers.CacheControl="private, no-store";
        if(!await Allowed(permissions,user,tenant,ct))return Results.NotFound();
        if(afterUserId<0 || size is <1 or >100)return Results.BadRequest();
        if(!await db.AudiencePackages.AnyAsync(x=>x.TenantId==tenant && x.Id==id,ct))return Results.NotFound();
        var rows=await db.AudiencePackageMemberships.AsNoTracking().Where(x=>x.TenantId==tenant && x.PackageId==id && x.UserId>afterUserId)
            .OrderBy(x=>x.UserId).Take(size+1).ToListAsync(ct);
        var items=rows.Take(size).ToArray();
        return Results.Ok(new {items,hasMore=rows.Count>size,nextAfterUserId=rows.Count>size?(long?)items[^1].UserId:null});
    }
    private static async Task<IResult> Assign(Guid tenant,Guid id,long actor,MembershipRequest input,LibraryDbContext db,RadioDbContext radio,
        TenantPermissionService permissions,ClaimsPrincipal user,HttpContext http,CancellationToken ct)
    {
        http.Response.Headers.CacheControl="private, no-store";
        var issuer=AudienceEntitlement.Actor(user);
        if(issuer<=0 || !await Allowed(permissions,user,tenant,ct))return Results.NotFound();
        if(actor<=0 || input.EndsUtc<=input.StartsUtc || input.EndsUtc-input.StartsUtc>TimeSpan.FromDays(366) ||
            (!input.Revoked && input.EndsUtc<=DateTimeOffset.UtcNow) ||
            (input.RowVersion is not null && input.RowVersion.Length!=8))return Results.BadRequest();
        if(!input.Revoked && !await radio.CompanyUsers.AnyAsync(x=>x.UserId==actor && x.Company.PublicId==tenant && x.Company.IsActive && !x.Company.IsDeleted,ct))return Results.NotFound();
        await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
        if(!await db.AudiencePackages.AnyAsync(x=>x.TenantId==tenant && x.Id==id && (x.Enabled || input.Revoked),ct))return Results.NotFound();
        var row=await db.AudiencePackageMemberships.SingleOrDefaultAsync(x=>x.TenantId==tenant && x.PackageId==id && x.UserId==actor,ct);
        var before=row is null?null:JsonSerializer.Serialize(new {row.StartsUtc,row.EndsUtc,row.Revoked});
        if(row is null)
        {
            if(input.Revoked)return Results.NotFound();
            if(input.RowVersion is not null)return Results.Conflict();
            row=new AudiencePackageMembership{TenantId=tenant,PackageId=id,UserId=actor};db.AudiencePackageMemberships.Add(row);
        }
        else if(input.RowVersion is null || !row.RowVersion.SequenceEqual(input.RowVersion))return Results.Conflict();
        if(!input.Revoked)
        {row.StartsUtc=input.StartsUtc.ToUniversalTime();row.EndsUtc=input.EndsUtc.ToUniversalTime();}
        row.Revoked=input.Revoked;row.ActorId=issuer;
        var action=before is null?"Assign":"Renew";
        if(input.Revoked)action="Revoke";
        db.AudiencePackageAudits.Add(new AudiencePackageAudit{TenantId=tenant,PackageId=id,ActorId=issuer,UserId=actor,
            Action=action,BeforeJson=before,
            AfterJson=JsonSerializer.Serialize(new {row.StartsUtc,row.EndsUtc,row.Revoked}),CreatedUtc=DateTimeOffset.UtcNow});
        try{await db.SaveChangesAsync(ct);await tx.CommitAsync(ct);}catch(DbUpdateException){return Results.Conflict();}
        return Results.Ok(new {row.PackageId,row.UserId,row.StartsUtc,row.EndsUtc,row.Revoked,row.RowVersion});
    }
    private static async Task<IResult> Audit(Guid tenant,Guid id,LibraryDbContext db,TenantPermissionService permissions,
        ClaimsPrincipal user,HttpContext http,CancellationToken ct,int page=1,int size=50)
    {
        http.Response.Headers.CacheControl="private, no-store";
        if(!await Allowed(permissions,user,tenant,ct))return Results.NotFound();
        if(!ValidPage(page,size))return Results.BadRequest();
        if(!await db.AudiencePackages.AnyAsync(x=>x.TenantId==tenant && x.Id==id,ct))return Results.NotFound();
        var rows=await db.AudiencePackageAudits.AsNoTracking().Where(x=>x.TenantId==tenant && x.PackageId==id)
            .OrderByDescending(x=>x.CreatedUtc).ThenBy(x=>x.Id).Skip((page-1)*size).Take(size+1).ToListAsync(ct);
        return Results.Ok(new {page,size,hasMore=rows.Count>size,items=rows.Take(size)});
    }
    private static async Task<IResult> Mine(Guid tenant,LibraryDbContext db,TenantAccess access,ClaimsPrincipal user,HttpContext http,CancellationToken ct,int page=1,int size=50)
    {
        http.Response.Headers.CacheControl="private, no-store";
        var actor=AudienceEntitlement.Actor(user);var now=DateTimeOffset.UtcNow;
        if(actor<=0 || !await access.Companies(user).AnyAsync(x=>x.PublicId==tenant,ct))return Results.NotFound();
        if(!ValidPage(page,size))return Results.BadRequest();
        var rows=await (from m in db.AudiencePackageMemberships.AsNoTracking()
            join p in db.AudiencePackages.AsNoTracking() on new {m.TenantId,Id=m.PackageId} equals new {p.TenantId,p.Id}
            where m.TenantId==tenant && m.UserId==actor
            orderby m.EndsUtc descending,m.PackageId
            select new {m.PackageId,p.Name,p.Enabled,m.StartsUtc,m.EndsUtc,m.Revoked})
            .Skip((page-1)*size).Take(size+1).ToListAsync(ct);
        return Results.Ok(new {page,size,hasMore=rows.Count>size,items=rows.Take(size).Select(x=>
        {
            string state;
            if(x.Revoked)state="Revoked";
            else if(!x.Enabled)state="Disabled";
            else if(x.EndsUtc<=now)state="Expired";
            else if(x.StartsUtc>now)state="Scheduled";
            else state="Active";
            return new {x.PackageId,x.Name,x.StartsUtc,x.EndsUtc,state};
        })});
    }
}
