#nullable enable
using System.Security.Claims;
using Kian.InternetRadio.Api.Tenancy;
using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Api.Platform;

// Advisory audience metadata only; actual playback independently authorizes every request.
internal static class AudienceEntitlement
{
    internal sealed record Status(string State,bool Entitled,DateTimeOffset? StartsUtc,DateTimeOffset? EndsUtc);
    internal static long Actor(ClaimsPrincipal user)=>
        long.TryParse(user.FindFirst(ClaimTypes.NameIdentifier)?.Value, System.Globalization.CultureInfo.InvariantCulture,out var id)?id:0;

    internal static async Task<Dictionary<Guid,Status>> ReadAsync(LibraryDbContext db,Guid tenant,long actor,
        IEnumerable<Guid> contentIds,DateTimeOffset now,CancellationToken ct)
    {
        var ids=contentIds.Distinct().ToArray();
        if(ids.Length>200)throw new ArgumentOutOfRangeException(nameof(contentIds));
        if(actor<=0)throw new ArgumentOutOfRangeException(nameof(actor));
        if(ids.Length==0)return new Dictionary<Guid,Status>();
        // One SQL statement, with the current user's grant only. Never return issuer or other users.
        var rows=await (from item in db.Contents.AsNoTracking()
            where item.TenantId==tenant && ids.Contains(item.Id)
            join policy in db.ContentAccessPolicies.AsNoTracking().Where(x=>x.TenantId==tenant)
                on item.Id equals policy.ContentId into policies
            from policy in policies.DefaultIfEmpty()
            join grant in db.ContentAccessGrants.AsNoTracking().Where(x=>x.TenantId==tenant && x.UserId==actor)
                on item.Id equals grant.ContentId into grants
            from grant in grants.DefaultIfEmpty()
            select new {item.Id,Mode=policy==null?"Free":policy.Mode,
                Starts=grant==null?(DateTimeOffset?)null:grant.StartsUtc,Ends=grant==null?(DateTimeOffset?)null:grant.EndsUtc,
                PackageEnds=(from link in db.AudiencePackageContents
                    join membership in db.AudiencePackageMemberships on new {link.TenantId,link.PackageId} equals new {membership.TenantId,membership.PackageId}
                    where link.TenantId==tenant && link.ContentId==item.Id && membership.UserId==actor &&
                        !membership.Revoked && membership.StartsUtc<=now && membership.EndsUtc>now &&
                        db.AudiencePackages.Any(p=>p.TenantId==tenant && p.Id==link.PackageId && p.Enabled)
                    select (DateTimeOffset?)membership.EndsUtc).Max()})
            .ToListAsync(ct);
        return rows.ToDictionary(x=>x.Id,x=>
        {
            if(string.Equals(x.Mode, "Free", StringComparison.Ordinal))return new Status("Free",true,null,null);
            if(x.PackageEnds is not null && !(x.Starts<=now && x.Ends>now))return new Status("Package",true,null,x.PackageEnds);
            if(x.Starts is null || x.Ends is null)return new Status("Locked",false,null,null);
            if(x.Ends<=now)return new Status("Expired",false,x.Starts,x.Ends);
            if(x.Starts>now)return new Status("Scheduled",false,x.Starts,x.Ends);
            return new Status("Granted",true,x.Starts,x.Ends);
        });
    }
    internal static void Map(RouteGroupBuilder group)
    {
        group.MapGet("/centers/{center:guid}/on-demand/{content:guid}/my-access",Read);
        group.MapGet("/centers/{center:guid}/me/entitlements",List);
    }
    private static async Task<IResult> Read(Guid tenant,Guid center,Guid content,LibraryDbContext db,TenantAccess access,
        ClaimsPrincipal user,HttpContext http,CancellationToken ct)
    {
        http.Response.Headers.CacheControl="private, no-store";
        var actor=Actor(user);var now=DateTimeOffset.UtcNow;
        if(actor<=0 || !await access.Centers(user,tenant).AnyAsync(x=>x.PublicId==center,ct))return Results.NotFound();
        if(!await OnDemandCatalogEndpoints.Available(db,tenant,center,now,PlaybackAccess.Region(http,http.RequestServices.GetRequiredService<IConfiguration>()))
            .AnyAsync(x=>x.Id==content,ct))return Results.NotFound();
        var result=await ReadAsync(db,tenant,actor,new[]{content},now,ct);
        return result.TryGetValue(content,out var status)?Results.Ok(new {contentId=content,access=status}):Results.NotFound();
    }
    private static async Task<IResult> List(Guid tenant,Guid center,LibraryDbContext db,TenantAccess access,
        ClaimsPrincipal user,HttpContext http,CancellationToken ct,int page=1,int size=24)
    {
        http.Response.Headers.CacheControl="private, no-store";
        var actor=Actor(user);var now=DateTimeOffset.UtcNow;
        if(actor<=0 || !await access.Centers(user,tenant).AnyAsync(x=>x.PublicId==center,ct))return Results.NotFound();
        if(page is <1 or >1000 || size is <1 or >100)return Results.BadRequest();
        var available=OnDemandCatalogEndpoints.Available(db,tenant,center,now,PlaybackAccess.Region(http,http.RequestServices.GetRequiredService<IConfiguration>()));
        var rows=await LocalizedContent.Project(db,available.Where(x=>db.ContentAccessGrants.Any(g=>g.TenantId==tenant && g.ContentId==x.Id && g.UserId==actor) ||
            db.AudiencePackageContents.Any(link=>link.TenantId==tenant && link.ContentId==x.Id &&
                db.AudiencePackages.Any(p=>p.TenantId==tenant && p.Id==link.PackageId && p.Enabled) &&
                db.AudiencePackageMemberships.Any(m=>m.TenantId==tenant && m.PackageId==link.PackageId && m.UserId==actor &&
                    !m.Revoked && m.StartsUtc<=now && m.EndsUtc>now))),http)
            .OrderBy(x=>x.Id).Skip((page-1)*size).Take(size+1).Select(x=>new {x.Id,x.Title,x.MediaKind,x.TranslationCulture}).ToListAsync(ct);
        var visible=rows.Take(size).ToArray();
        var statuses=await ReadAsync(db,tenant,actor,visible.Select(x=>x.Id),now,ct);
        return Results.Ok(new {page,size,hasMore=rows.Count>size,items=visible.Select(x=>new {x.Id,x.Title,x.MediaKind,x.TranslationCulture,access=statuses.GetValueOrDefault(x.Id)})});
    }
}
