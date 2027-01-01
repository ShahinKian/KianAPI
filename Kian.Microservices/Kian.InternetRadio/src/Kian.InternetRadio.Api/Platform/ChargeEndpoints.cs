#nullable enable
using System.Security.Claims;
using Kian.Core.Globalization;
using Kian.InternetRadio.Api.Tenancy;
using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Api.Platform;
public static class ChargeEndpoints
{
    public static void Map(RouteGroupBuilder group)
    {
        group.MapPost("/charge-rules",Create).RequireAuthorization("PlatformAdmin");
        group.MapGet("/charge-rules",List).RequireAuthorization("PlatformAdmin");
        group.MapGet("/invoices/{invoice:guid}/charges",Read);
    }
    private static Task<bool> Allowed(TenantAccess access,ClaimsPrincipal user,Guid tenant,CancellationToken ct)=>
        access.Companies(user,true).AnyAsync(x=>x.PublicId==tenant,ct);
    public sealed record Request(Guid PlanId,string? Country,string Currency,string DiscountKind,decimal DiscountValue,
        decimal TaxPercent,DateTimeOffset StartsUtc,DateTimeOffset? EndsUtc);
    private static async Task<IResult> Create(Guid tenant,Request input,CommercialDbContext db,TenantAccess access,
        ClaimsPrincipal user,CancellationToken ct)
    {
        if(!await Allowed(access,user,tenant,ct)) return Results.NotFound();
        if(!ChargePolicy.ValidRule(input.Currency,input.DiscountKind,input.DiscountValue,input.TaxPercent) ||
            (input.Country is not null && (input.Country.Length!=2 || input.Country.Any(c=>c<'A'||c>'Z'))) ||
            input.EndsUtc<=input.StartsUtc || input.StartsUtc<DateTimeOffset.UtcNow.AddDays(-1) ||
            !long.TryParse(user.FindFirst(ClaimTypes.NameIdentifier)?.Value, System.Globalization.CultureInfo.InvariantCulture,out var actor) || actor<=0) return Results.BadRequest();
        if(!await db.Plans.AnyAsync(x=>x.Id==input.PlanId && x.Active,ct)) return Results.NotFound();
        var row=new ChargeRule{TenantId=tenant,PlanId=input.PlanId,Country=input.Country,Currency=input.Currency,
            DiscountKind=input.DiscountKind,DiscountValue=input.DiscountValue,TaxPercent=input.TaxPercent,
            StartsUtc=input.StartsUtc.ToUniversalTime(),EndsUtc=input.EndsUtc?.ToUniversalTime(),RecordedUtc=DateTimeOffset.UtcNow,ActorId=actor};
        db.ChargeRules.Add(row);await db.SaveChangesAsync(ct);
        return Results.Ok(new {row.Id});
    }
    private static async Task<IResult> List(Guid tenant,CommercialDbContext db,TenantAccess access,ClaimsPrincipal user,HttpContext http,
        CancellationToken ct,int page=1,int size=50)
    {
        if(!await Allowed(access,user,tenant,ct)) return Results.NotFound();
        if(page is <1 or >1000 || size is <1 or >100)return Results.BadRequest();
        var rows=await db.ChargeRules.AsNoTracking().Where(x=>x.TenantId==tenant).OrderByDescending(x=>x.RecordedUtc).ThenBy(x=>x.Id)
            .Skip((page-1)*size).Take(size+1).ToListAsync(ct);
        http.Response.Headers.CacheControl="private, no-store";
        return Results.Ok(new {page,size,hasMore=rows.Count>size,items=rows.Take(size)});
    }
    private static async Task<IResult> Read(Guid tenant,Guid invoice,CommercialDbContext db,TenantAccess access,ClaimsPrincipal user,HttpContext http,CancellationToken ct)
    {
        if(!await Allowed(access,user,tenant,ct)) return Results.NotFound();
        if(!await db.Invoices.AnyAsync(x=>x.TenantId==tenant && x.Id==invoice,ct)) return Results.NotFound();
        var row=await db.InvoiceCharges.AsNoTracking().SingleOrDefaultAsync(x=>x.TenantId==tenant && x.InvoiceId==invoice,ct);
        http.Response.Headers.CacheControl="private, no-store";
        return Results.Ok(new {available=row is not null,charges=row});
    }
}
