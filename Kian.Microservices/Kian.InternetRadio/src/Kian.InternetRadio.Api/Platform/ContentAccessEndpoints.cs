#nullable enable
using System.Security.Claims;
using Kian.InternetRadio.Api.Tenancy;
using Kian.InternetRadio.DataAccess.Context;
using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Api.Platform;
public static class ContentAccessEndpoints
{
    public static void Map(RouteGroupBuilder group)
    {
        AudiencePackageEndpoints.Map(group);
        group.MapGet("/contents/{content:guid}/access",Read);
        group.MapPut("/contents/{content:guid}/access",Save);
        group.MapGet("/contents/{content:guid}/access/grants",List);
        group.MapGet("/contents/{content:guid}/access/audit",Audit);
        group.MapPut("/contents/{content:guid}/access/grants/{actor:long}",Grant);
        group.MapDelete("/contents/{content:guid}/access/grants/{actor:long}",Revoke);
    }
    private static Task<bool> Allowed(TenantPermissionService permissions,ClaimsPrincipal user,Guid tenant,CancellationToken ct)=>
        permissions.AllowsAsync(user,tenant,TenantPermissions.ContentRightsManage,null,ct);
    public sealed record PolicyRequest(string Mode,byte[]? RowVersion);
    public sealed record GrantRequest(DateTimeOffset StartsUtc,DateTimeOffset EndsUtc,byte[]? RowVersion);
    private static async Task<IResult> Read(Guid tenant,Guid content,LibraryDbContext db,TenantPermissionService permissions,
        ClaimsPrincipal user,HttpContext http,CancellationToken ct)
    {
        http.Response.Headers.CacheControl="private, no-store";
        if(!await Allowed(permissions,user,tenant,ct) || !await db.Contents.AnyAsync(x=>x.TenantId==tenant && x.Id==content,ct))return Results.NotFound();
        var policy=await db.ContentAccessPolicies.AsNoTracking().SingleOrDefaultAsync(x=>x.TenantId==tenant && x.ContentId==content,ct);
        return Results.Ok(new {mode=policy?.Mode??"Free",rowVersion=policy?.RowVersion});
    }
    private static async Task<IResult> Save(Guid tenant,Guid content,PolicyRequest input,LibraryDbContext db,TenantPermissionService permissions,
        ClaimsPrincipal user,HttpContext http,CancellationToken ct)
    {
        http.Response.Headers.CacheControl="private, no-store";
        if(!await Allowed(permissions,user,tenant,ct))return Results.NotFound();
        if(!long.TryParse(user.FindFirst(ClaimTypes.NameIdentifier)?.Value, System.Globalization.CultureInfo.InvariantCulture,out var issuer) || issuer<=0)return Results.NotFound();
        if(input.Mode is not ("Free" or "GrantRequired") || (input.RowVersion is not null && input.RowVersion.Length!=8))return Results.BadRequest();
        await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
        if(!await db.Rights.AnyAsync(x=>x.TenantId==tenant && x.ContentId==content,ct))return Results.NotFound();
        var row=await db.ContentAccessPolicies.SingleOrDefaultAsync(x=>x.TenantId==tenant && x.ContentId==content,ct);
        var before=row?.Mode;
        if(row is null)
        {
            if(input.RowVersion is not null)return Results.Conflict();
            row=new ContentAccessPolicy{TenantId=tenant,ContentId=content,Mode=input.Mode};db.ContentAccessPolicies.Add(row);
        }
        else
        {
            if(input.RowVersion is null || !row.RowVersion.SequenceEqual(input.RowVersion))return Results.Conflict();
            row.Mode=input.Mode;
        }
        if(!string.Equals(before, row.Mode, StringComparison.Ordinal))
            db.ContentAccessAudits.Add(new ContentAccessAudit{TenantId=tenant,ContentId=content,ActorId=issuer,
                Action="Policy",BeforeMode=before,AfterMode=row.Mode,CreatedUtc=DateTimeOffset.UtcNow});
        try{await db.SaveChangesAsync(ct);await tx.CommitAsync(ct);}catch(DbUpdateException){return Results.Conflict();}
        return Results.Ok(new {row.Mode,row.RowVersion});
    }
    private static async Task<IResult> Grant(Guid tenant,Guid content,long actor,GrantRequest input,LibraryDbContext db,
        RadioDbContext radio,TenantPermissionService permissions,ClaimsPrincipal user,HttpContext http,CancellationToken ct)
    {
        http.Response.Headers.CacheControl="private, no-store";
        if(!await Allowed(permissions,user,tenant,ct))return Results.NotFound();
        if(actor<=0 || !long.TryParse(user.FindFirst(ClaimTypes.NameIdentifier)?.Value, System.Globalization.CultureInfo.InvariantCulture,out var issuer) || issuer<=0 ||
            input.EndsUtc<=input.StartsUtc || input.EndsUtc<=DateTimeOffset.UtcNow ||
            input.EndsUtc-input.StartsUtc>TimeSpan.FromDays(366) || (input.RowVersion is not null && input.RowVersion.Length!=8))return Results.BadRequest();
        if(!await radio.CompanyUsers.AnyAsync(x=>x.UserId==actor && x.Company.PublicId==tenant && x.Company.IsActive && !x.Company.IsDeleted,ct))return Results.NotFound();
        await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
        if(!await db.ContentAccessPolicies.AnyAsync(x=>x.TenantId==tenant && x.ContentId==content && x.Mode=="GrantRequired",ct))return Results.NotFound();
        var row=await db.ContentAccessGrants.SingleOrDefaultAsync(x=>x.TenantId==tenant && x.ContentId==content && x.UserId==actor,ct);
        var beforeStart=row?.StartsUtc;var beforeEnd=row?.EndsUtc;
        if(row is null)
        {
            if(input.RowVersion is not null)return Results.Conflict();
            row=new ContentAccessGrant{TenantId=tenant,ContentId=content,UserId=actor};db.ContentAccessGrants.Add(row);
        }
        else if(input.RowVersion is null || !row.RowVersion.SequenceEqual(input.RowVersion))return Results.Conflict();
        row.StartsUtc=input.StartsUtc.ToUniversalTime();row.EndsUtc=input.EndsUtc.ToUniversalTime();row.ActorId=issuer;
        db.ContentAccessAudits.Add(new ContentAccessAudit{TenantId=tenant,ContentId=content,ActorId=issuer,UserId=actor,
            Action=beforeStart is null?"Grant":"Update",BeforeStartsUtc=beforeStart,BeforeEndsUtc=beforeEnd,
            AfterStartsUtc=row.StartsUtc,AfterEndsUtc=row.EndsUtc,CreatedUtc=DateTimeOffset.UtcNow});
        try{await db.SaveChangesAsync(ct);await tx.CommitAsync(ct);}catch(DbUpdateException){return Results.Conflict();}
        return Results.Ok(new {row.UserId,row.StartsUtc,row.EndsUtc,row.RowVersion});
    }
    private static async Task<IResult> Revoke(Guid tenant,Guid content,long actor,LibraryDbContext db,TenantPermissionService permissions,
        ClaimsPrincipal user,HttpContext http,CancellationToken ct)
    {
        http.Response.Headers.CacheControl="private, no-store";
        if(!await Allowed(permissions,user,tenant,ct) || !long.TryParse(user.FindFirst(ClaimTypes.NameIdentifier)?.Value, System.Globalization.CultureInfo.InvariantCulture,out var issuer) || issuer<=0)return Results.NotFound();
        if(actor<=0)return Results.BadRequest();
        await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
        var row=await db.ContentAccessGrants.SingleOrDefaultAsync(x=>x.TenantId==tenant && x.ContentId==content && x.UserId==actor,ct);
        if(row is null)return Results.NotFound();
        db.ContentAccessAudits.Add(new ContentAccessAudit{TenantId=tenant,ContentId=content,ActorId=issuer,UserId=actor,
            Action="Revoke",BeforeStartsUtc=row.StartsUtc,BeforeEndsUtc=row.EndsUtc,CreatedUtc=DateTimeOffset.UtcNow});
        db.ContentAccessGrants.Remove(row);
        try{await db.SaveChangesAsync(ct);await tx.CommitAsync(ct);}catch(DbUpdateException){return Results.Conflict();}
        return Results.NoContent();
    }
    private static async Task<IResult> List(Guid tenant,Guid content,LibraryDbContext db,TenantPermissionService permissions,
        ClaimsPrincipal user,HttpContext http,CancellationToken ct,long afterUserId=0,int size=50,string? state=null)
    {
        http.Response.Headers.CacheControl="private, no-store";
        if(!await Allowed(permissions,user,tenant,ct) || !await db.Contents.AnyAsync(x=>x.TenantId==tenant && x.Id==content,ct))return Results.NotFound();
        if(afterUserId<0 || size is <1 or >100 || state is not (null or "Active" or "Scheduled" or "Expired"))return Results.BadRequest();
        var now=DateTimeOffset.UtcNow;
        var query=db.ContentAccessGrants.AsNoTracking().Where(x=>x.TenantId==tenant && x.ContentId==content && x.UserId>afterUserId);
        query=state switch
        {
            "Active"=>query.Where(x=>x.StartsUtc<=now && x.EndsUtc>now),
            "Scheduled"=>query.Where(x=>x.StartsUtc>now),
            "Expired"=>query.Where(x=>x.EndsUtc<=now),
            _=>query
        };
        var rows=await query.OrderBy(x=>x.UserId).Take(size+1).ToListAsync(ct);
        var items=rows.Take(size).Select(x=>
        {
            var itemState=x.StartsUtc>now?"Scheduled":"Active";
            if(x.EndsUtc<=now)itemState="Expired";
            return new {x.UserId,x.StartsUtc,x.EndsUtc,x.ActorId,x.RowVersion,state=itemState};
        }).ToArray();
        return Results.Ok(new {items,hasMore=rows.Count>size,nextAfterUserId=rows.Count>size?(long?)items[^1].UserId:null});
    }
    private static async Task<IResult> Audit(Guid tenant,Guid content,LibraryDbContext db,TenantPermissionService permissions,
        ClaimsPrincipal user,HttpContext http,CancellationToken ct,int page=1,int size=50)
    {
        http.Response.Headers.CacheControl="private, no-store";
        if(!await Allowed(permissions,user,tenant,ct) || !await db.Contents.AnyAsync(x=>x.TenantId==tenant && x.Id==content,ct))return Results.NotFound();
        if(page is <1 or >1000 || size is <1 or >100)return Results.BadRequest();
        var rows=await db.ContentAccessAudits.AsNoTracking().Where(x=>x.TenantId==tenant && x.ContentId==content)
            .OrderByDescending(x=>x.CreatedUtc).ThenBy(x=>x.Id).Skip((page-1)*size).Take(size+1).ToListAsync(ct);
        return Results.Ok(new {items=rows.Take(size),hasMore=rows.Count>size});
    }
}
