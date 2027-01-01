#nullable enable
using System.Security.Claims;
using Kian.InternetRadio.Api.Platform.Infrastructure;
using Kian.InternetRadio.Api.Tenancy;
using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Api.Platform;

// Advisory routing only. Never return an alternate origin URL or grant access.
public static class RegionalCdnEndpoints
{
    public static void Map(RouteGroupBuilder group)
    {
        group.MapGet("/tenants/{tenant:guid}/cdn-routes",List);
        group.MapPut("/tenants/{tenant:guid}/cdn-routes/{country}/{edge}",Save);
    }
    private static bool ValidCode(string? code)=>code is {Length:>=1 and <=40} &&
        code.All(c=>char.IsAsciiLetterLower(c)||char.IsAsciiDigit(c)||c=='-');
    private static bool Configured(IConfiguration config,string code)=>
        ValidCode(code) && config.GetValue<bool>($"RegionalAccess:Cdn:Edges:{code}:Enabled") &&
        config.GetValue<bool>($"RegionalAccess:Cdn:Edges:{code}:PrivateNoStore");
    internal static async Task<string?> SelectAsync(MediaAssetDbContext db,Guid tenant,HttpContext http,IConfiguration config,CancellationToken ct)
    {
        if(!config.GetValue<bool>("RegionalAccess:Cdn:Enabled"))return null;
        var country=PlaybackAccess.Region(http,config);
        if(country is null)return null;
        var candidates=await db.CdnRoutes.AsNoTracking().Where(x=>x.TenantId==tenant && x.Country==country && x.Enabled)
            .OrderBy(x=>x.Priority).ThenBy(x=>x.EdgeCode).Select(x=>x.EdgeCode).Take(100).ToListAsync(ct);
        return candidates.FirstOrDefault(x=>Configured(config,x));
    }
    public sealed record Request(bool Enabled,int Priority,byte[]? RowVersion);
    private static async Task<IResult> Save(Guid tenant,string country,string edge,Request input,MediaAssetDbContext db,
        TenantAccess access,ClaimsPrincipal user,IConfiguration config,CancellationToken ct)
    {
        if(!await access.Companies(user).AnyAsync(x=>x.PublicId==tenant,ct))return Results.NotFound();
        if(!RegionalPriceEndpoints.ValidCountry(country)||!ValidCode(edge)||input.Priority is <0 or >1000 ||
            (input.Enabled && !Configured(config,edge)) || (input.RowVersion is not null && input.RowVersion.Length!=8) ||
            !long.TryParse(user.FindFirst(ClaimTypes.NameIdentifier)?.Value, System.Globalization.CultureInfo.InvariantCulture,out var actor)||actor<=0)return Results.BadRequest();
        await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
        var row=await db.CdnRoutes.SingleOrDefaultAsync(x=>x.TenantId==tenant && x.Country==country && x.EdgeCode==edge,ct);
        if(row is null)
        {
            if(input.RowVersion is not null)return Results.Conflict();
            if(await db.CdnRoutes.CountAsync(x=>x.TenantId==tenant,ct)>=100)return Results.Conflict("Route limit reached.");
            row=new TenantCdnRoute{TenantId=tenant,Country=country,EdgeCode=edge};
            db.CdnRoutes.Add(row);
        }
        else if(input.RowVersion is null||!row.RowVersion.SequenceEqual(input.RowVersion))return Results.Conflict();
        row.Enabled=input.Enabled;row.Priority=input.Priority;row.ActorId=actor;row.UpdatedUtc=DateTimeOffset.UtcNow;
        try{await db.SaveChangesAsync(ct);await tx.CommitAsync(ct);}catch(DbUpdateException){return Results.Conflict();}
        return Results.Ok(new {row.Country,row.EdgeCode,row.Priority,row.Enabled,row.RowVersion});
    }
    private static async Task<IResult> List(Guid tenant,MediaAssetDbContext db,TenantAccess access,ClaimsPrincipal user,
        IConfiguration config,HttpContext http,CancellationToken ct)
    {
        if(!await access.Companies(user).AnyAsync(x=>x.PublicId==tenant,ct))return Results.NotFound();
        var rows=await db.CdnRoutes.AsNoTracking().Where(x=>x.TenantId==tenant).OrderBy(x=>x.Country)
            .ThenBy(x=>x.Priority).ThenBy(x=>x.EdgeCode).Take(100).ToListAsync(ct);
        http.Response.Headers.CacheControl="private, no-store";
        return Results.Ok(new {enabled=config.GetValue<bool>("RegionalAccess:Cdn:Enabled"),items=rows.Select(x=>new
            {x.Country,x.EdgeCode,x.Enabled,x.Priority,x.RowVersion,configured=Configured(config,x.EdgeCode)})});
    }
}
