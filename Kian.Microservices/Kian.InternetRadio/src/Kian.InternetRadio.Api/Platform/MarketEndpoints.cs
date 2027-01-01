#nullable enable
using System.Security.Claims;
using Kian.Core.Globalization;
using Kian.InternetRadio.Api.Tenancy;
using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Api.Platform;
public static class MarketEndpoints
{
    public static void Map(RouteGroupBuilder group)
    {
        group.MapGet("/markets",List);
        group.MapPut("/markets/{country}/{currency}",Save).RequireAuthorization("PlatformAdmin");
    }
    private static Task<bool> Allowed(TenantAccess access,ClaimsPrincipal user,Guid tenant,CancellationToken ct)=>
        access.Companies(user,true).AnyAsync(x=>x.PublicId==tenant,ct);
    internal static async Task<bool> EligibleAsync(CommercialDbContext db,Guid tenant,string? country,string currency,CancellationToken ct)
    {
        var markets=db.Markets.AsNoTracking().Where(x=>x.TenantId==tenant);
        if(country is null)
        {
            // Preserve legacy base pricing until an administrator configures the tenant.
            if(!await markets.AnyAsync(ct))return true;
            return await markets.AnyAsync(x=>x.Enabled && x.AllowBasePrice && x.Currency==currency,ct);
        }
        // Regional prices require explicit administrative approval, even for legacy tenants.
        return await markets.AnyAsync(x=>x.Enabled && x.Country==country && x.Currency==currency,ct);
    }
    public sealed record Request(bool Enabled,bool AllowBasePrice,string Reference,byte[]? RowVersion);
    private static async Task<IResult> Save(Guid tenant,string country,string currency,Request input,CommercialDbContext db,
        TenantAccess access,ClaimsPrincipal user,CancellationToken ct)
    {
        if(!await Allowed(access,user,tenant,ct))return Results.NotFound();
        if(!RegionalPriceEndpoints.ValidCountry(country)||MoneyPolicy.MinorUnits(currency) is null||
            string.IsNullOrWhiteSpace(input.Reference)||input.Reference.Length>150||input.Reference.Any(char.IsControl)||
            (input.RowVersion is not null && input.RowVersion.Length!=8)||
            !long.TryParse(user.FindFirst(ClaimTypes.NameIdentifier)?.Value, System.Globalization.CultureInfo.InvariantCulture,out var actor)||actor<=0)return Results.BadRequest();
        await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
        var row=await db.Markets.SingleOrDefaultAsync(x=>x.TenantId==tenant && x.Country==country && x.Currency==currency,ct);
        if(row is null)
        {
            if(input.RowVersion is not null)return Results.Conflict();
            if(await db.Markets.CountAsync(x=>x.TenantId==tenant,ct)>=100)return Results.Conflict("Market limit reached.");
            row=new TenantMarket{TenantId=tenant,Country=country,Currency=currency};
            db.Markets.Add(row);
        }
        else if(input.RowVersion is null||!row.RowVersion.SequenceEqual(input.RowVersion))return Results.Conflict();
        row.Enabled=input.Enabled;row.AllowBasePrice=input.AllowBasePrice;
        row.Reference=input.Reference.Trim();row.ActorId=actor;row.UpdatedUtc=DateTimeOffset.UtcNow;
        try{await db.SaveChangesAsync(ct);await tx.CommitAsync(ct);}catch(DbUpdateException){return Results.Conflict();}
        return Results.Ok(new {row.Country,row.Currency,row.Enabled,row.AllowBasePrice,row.RowVersion});
    }
    private static async Task<IResult> List(Guid tenant,CommercialDbContext db,TenantAccess access,ClaimsPrincipal user,
        HttpContext http,CancellationToken ct)
    {
        if(!await Allowed(access,user,tenant,ct))return Results.NotFound();
        var rows=await db.Markets.AsNoTracking().Where(x=>x.TenantId==tenant).OrderBy(x=>x.Country).ThenBy(x=>x.Currency)
            .Select(x=>new {x.Country,x.Currency,x.Enabled,x.AllowBasePrice,x.UpdatedUtc,x.RowVersion}).Take(100).ToListAsync(ct);
        http.Response.Headers.CacheControl="private, no-store";
        return Results.Ok(new {configured=rows.Count>0,items=rows});
    }
}
