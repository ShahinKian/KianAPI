#nullable enable
using System.Security.Claims;
using Kian.Core.Globalization;
using Kian.InternetRadio.Api.Tenancy;
using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Api.Platform;
public static class FinancialReferenceEndpoints
{
    public static void Map(RouteGroupBuilder group)
    {
        group.MapGet("/invoices/{invoice:guid}/price-snapshot",Snapshot);
        group.MapPost("/exchange-rates",Record).RequireAuthorization("PlatformAdmin");
        group.MapGet("/exchange-rates",List).RequireAuthorization("PlatformAdmin");
    }
    private static Task<bool> Allowed(TenantAccess access,ClaimsPrincipal user,Guid tenant,CancellationToken ct)=>
        access.Companies(user,true).AnyAsync(x=>x.PublicId==tenant,ct);
    private static async Task<IResult> Snapshot(Guid tenant,Guid invoice,CommercialDbContext db,TenantAccess access,
        ClaimsPrincipal user,HttpContext http,CancellationToken ct)
    {
        if(!await Allowed(access,user,tenant,ct)) return Results.NotFound();
        if(!await db.Invoices.AnyAsync(x=>x.TenantId==tenant && x.Id==invoice,ct)) return Results.NotFound();
        var row=await db.PriceSnapshots.AsNoTracking().SingleOrDefaultAsync(x=>x.TenantId==tenant && x.InvoiceId==invoice,ct);
        http.Response.Headers.CacheControl="private, no-store";
        return Results.Ok(new {available=row is not null,snapshot=row is null?null:new {row.PlanId,row.RegionalPriceId,row.Country,
            row.Currency,row.MonthlyPrice,row.Months,row.Total,row.RecordedUtc}});
    }
    public sealed record RateRequest(string BaseCurrency,string QuoteCurrency,decimal Rate,string Source,DateTimeOffset EffectiveUtc);
    private static bool Pair(string? from,string? to)=>!string.Equals(from, to, StringComparison.Ordinal) && MoneyPolicy.MinorUnits(from) is not null && MoneyPolicy.MinorUnits(to) is not null;
    private static async Task<IResult> Record(Guid tenant,RateRequest input,CommercialDbContext db,TenantAccess access,
        ClaimsPrincipal user,CancellationToken ct)
    {
        if(!await Allowed(access,user,tenant,ct)) return Results.NotFound();
        var now=DateTimeOffset.UtcNow;
        if(!Pair(input.BaseCurrency,input.QuoteCurrency) || input.Rate<=0 || input.Rate>1000000000000m ||
            decimal.Round(input.Rate,12)!=input.Rate || string.IsNullOrWhiteSpace(input.Source) || input.Source.Length>100 ||
            input.Source.Any(char.IsControl) || input.EffectiveUtc>now || input.EffectiveUtc<now.AddYears(-10) ||
            !long.TryParse(user.FindFirst(ClaimTypes.NameIdentifier)?.Value, System.Globalization.CultureInfo.InvariantCulture,out var actor) || actor<=0) return Results.BadRequest();
        var row=new ExchangeRate{BaseCurrency=input.BaseCurrency,QuoteCurrency=input.QuoteCurrency,Rate=input.Rate,
            Source=input.Source.Trim(),EffectiveUtc=input.EffectiveUtc.ToUniversalTime(),RecordedUtc=now,ActorId=actor};
        db.ExchangeRates.Add(row);
        try{await db.SaveChangesAsync(ct);}
        catch(DbUpdateException){return Results.Conflict();}
        return Results.Ok(new {row.Id});
    }
    private static async Task<IResult> List(Guid tenant,string baseCurrency,string quoteCurrency,CommercialDbContext db,
        TenantAccess access,ClaimsPrincipal user,HttpContext http,CancellationToken ct,string? source=null,int page=1,int size=50)
    {
        if(!await Allowed(access,user,tenant,ct)) return Results.NotFound();
        if(!Pair(baseCurrency,quoteCurrency) || source?.Length>100 || page is <1 or >1000 || size is <1 or >100)
            return Results.BadRequest();
        var query=db.ExchangeRates.AsNoTracking().Where(x=>x.BaseCurrency==baseCurrency && x.QuoteCurrency==quoteCurrency);
        if(source is not null)query=query.Where(x=>x.Source==source);
        var rows=await query.OrderByDescending(x=>x.EffectiveUtc).ThenByDescending(x=>x.RecordedUtc).ThenBy(x=>x.Id)
            .Skip((page-1)*size).Take(size+1).ToListAsync(ct);
        http.Response.Headers.CacheControl="private, no-store";
        return Results.Ok(new {page,size,hasMore=rows.Count>size,items=rows.Take(size)});
    }
}
