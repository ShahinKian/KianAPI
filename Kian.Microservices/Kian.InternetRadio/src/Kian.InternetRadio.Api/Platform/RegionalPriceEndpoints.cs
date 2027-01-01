#nullable enable
using System.Security.Claims;
using System.Globalization;
using Kian.Core.Globalization;
using Kian.InternetRadio.Api.Tenancy;
using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Api.Platform;
public static class RegionalPriceEndpoints
{
    public static void Map(RouteGroupBuilder group)
    {
        group.MapPost("/plans/{plan:guid}/prices",Create).RequireAuthorization("PlatformAdmin");
        group.MapGet("/plans/{plan:guid}/prices",List);
    }
    private static Task<bool> Allowed(TenantAccess access,ClaimsPrincipal user,Guid tenant,CancellationToken ct)=>
        access.Companies(user,true).AnyAsync(x=>x.PublicId==tenant,ct);
    private static readonly HashSet<string> Countries=CultureInfo.GetCultures(CultureTypes.SpecificCultures)
        .Select(x=>CountryFromCulture(x.Name)).Where(x=>x is not null).Select(x=>x!).ToHashSet(StringComparer.Ordinal);
    private static string? CountryFromCulture(string name)
    {
        try{return new RegionInfo(name).TwoLetterISORegionName;}
        catch(ArgumentException){return null;}
    }
    internal static bool ValidCountry(string? value)=>value is {Length:2} && Countries.Contains(value);
    public sealed record Request(string Country,string Currency,decimal MonthlyPrice,DateTimeOffset StartsUtc,DateTimeOffset? EndsUtc);
    private static async Task<IResult> Create(Guid tenant,Guid plan,Request input,CommercialDbContext db,TenantAccess access,
        ClaimsPrincipal user,CancellationToken ct)
    {
        if(!await Allowed(access,user,tenant,ct)) return Results.NotFound();
        if(!ValidCountry(input.Country) || !MoneyPolicy.Valid(input.Currency,input.MonthlyPrice) ||
            input.MonthlyPrice>100000000000000m || input.EndsUtc<=input.StartsUtc ||
            input.StartsUtc<DateTimeOffset.UtcNow.AddDays(-1)) return Results.BadRequest();
        await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
        if(!await db.Plans.AnyAsync(x=>x.Id==plan && x.Active,ct)) return Results.NotFound();
        if(await db.RegionalPrices.AnyAsync(x=>x.PlanId==plan && x.Country==input.Country && x.Currency==input.Currency &&
            (input.EndsUtc==null || x.StartsUtc<input.EndsUtc) && (x.EndsUtc==null || x.EndsUtc>input.StartsUtc),ct))
            return Results.Conflict("Overlapping price period.");
        var row=new RegionalPlanPrice{PlanId=plan,Country=input.Country,Currency=input.Currency,MonthlyPrice=input.MonthlyPrice,
            StartsUtc=input.StartsUtc.ToUniversalTime(),EndsUtc=input.EndsUtc?.ToUniversalTime()};
        db.RegionalPrices.Add(row);
        try{await db.SaveChangesAsync(ct);await tx.CommitAsync(ct);}
        catch(DbUpdateException){return Results.Conflict();}
        return Results.Ok(new {row.Id});
    }
    private static async Task<IResult> List(Guid tenant,Guid plan,CommercialDbContext db,TenantAccess access,ClaimsPrincipal user,
        HttpContext http,CancellationToken ct,string? country=null,string? currency=null,int page=1,int size=50)
    {
        if(!await Allowed(access,user,tenant,ct)) return Results.NotFound();
        if((country is not null && !ValidCountry(country)) || (currency is not null && MoneyPolicy.MinorUnits(currency) is null) ||
            page is <1 or >1000 || size is <1 or >100) return Results.BadRequest();
        if(!await db.Plans.AnyAsync(x=>x.Id==plan && x.Active,ct)) return Results.NotFound();
        var now=DateTimeOffset.UtcNow;
        var query=db.RegionalPrices.AsNoTracking().Where(x=>x.PlanId==plan && x.StartsUtc<=now && (x.EndsUtc==null || x.EndsUtc>now));
        query=query.Where(x=>db.Markets.Any(m=>m.TenantId==tenant && m.Enabled && m.Country==x.Country && m.Currency==x.Currency));
        if(country is not null)query=query.Where(x=>x.Country==country);
        if(currency is not null)query=query.Where(x=>x.Currency==currency);
        var rows=await query.OrderBy(x=>x.Country).ThenBy(x=>x.Currency).ThenBy(x=>x.Id)
            .Skip((page-1)*size).Take(size+1).ToListAsync(ct);
        http.Response.Headers.CacheControl="private, no-store";
        return Results.Ok(new {page,size,hasMore=rows.Count>size,items=rows.Take(size)});
    }
}
