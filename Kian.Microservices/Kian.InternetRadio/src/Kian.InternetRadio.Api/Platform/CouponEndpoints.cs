#nullable enable
using System.Security.Claims;
using Kian.InternetRadio.Api.Tenancy;
using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Api.Platform;
public static class CouponEndpoints
{
    public static void Map(RouteGroupBuilder group)
    {
        group.MapPost("/coupons",Create).RequireAuthorization("PlatformAdmin");
        group.MapGet("/coupons",List).RequireAuthorization("PlatformAdmin");
        group.MapPut("/coupons/{coupon:guid}/enabled",SetEnabled).RequireAuthorization("PlatformAdmin");
        group.MapGet("/coupons/{coupon:guid}/redemptions",Redemptions).RequireAuthorization("PlatformAdmin");
    }
    internal static bool ValidCode(string? code)=>code is {Length:>=4 and <=40} &&
        code.All(c=>char.IsAsciiLetterOrDigit(c)||c=='-');
    private static Task<bool> Allowed(TenantAccess access,ClaimsPrincipal user,Guid tenant,CancellationToken ct)=>
        access.Companies(user,true).AnyAsync(x=>x.PublicId==tenant,ct);
    public sealed record Request(Guid RuleId,string Code,int MaxUses,DateTimeOffset StartsUtc,DateTimeOffset EndsUtc);
    private static async Task<IResult> Create(Guid tenant,Request input,CommercialDbContext db,TenantAccess access,
        ClaimsPrincipal user,CancellationToken ct)
    {
        if(!await Allowed(access,user,tenant,ct)) return Results.NotFound();
        var now=DateTimeOffset.UtcNow;
        if(!ValidCode(input.Code)||input.MaxUses is <1 or >1000000||input.EndsUtc<=input.StartsUtc||
            input.EndsUtc<=now||input.StartsUtc<now.AddDays(-1)||input.EndsUtc>now.AddYears(5)||
            !long.TryParse(user.FindFirst(ClaimTypes.NameIdentifier)?.Value, System.Globalization.CultureInfo.InvariantCulture,out var actor)||actor<=0) return Results.BadRequest();
        var rule=await db.ChargeRules.AsNoTracking().SingleOrDefaultAsync(x=>x.TenantId==tenant && x.Id==input.RuleId,ct);
        if(rule is null)return Results.NotFound();
        if(string.Equals(rule.DiscountKind, "None", StringComparison.Ordinal)||rule.DiscountValue<=0||input.StartsUtc<rule.StartsUtc||
            (rule.EndsUtc is not null && input.EndsUtc>rule.EndsUtc))return Results.BadRequest();
        var row=new PromotionCoupon{TenantId=tenant,RuleId=rule.Id,Code=input.Code.ToUpperInvariant(),MaxUses=input.MaxUses,
            StartsUtc=input.StartsUtc.ToUniversalTime(),EndsUtc=input.EndsUtc.ToUniversalTime(),RecordedUtc=now,ActorId=actor};
        db.Coupons.Add(row);
        try{await db.SaveChangesAsync(ct);}catch(DbUpdateException){return Results.Conflict();}
        return Results.Ok(new {row.Id,row.RowVersion});
    }
    public sealed record EnabledRequest(bool Enabled,byte[] RowVersion);
    private static async Task<IResult> SetEnabled(Guid tenant,Guid coupon,EnabledRequest input,CommercialDbContext db,
        TenantAccess access,ClaimsPrincipal user,CancellationToken ct)
    {
        if(!await Allowed(access,user,tenant,ct))return Results.NotFound();
        if(input.RowVersion is not {Length:8})return Results.BadRequest();
        var row=await db.Coupons.SingleOrDefaultAsync(x=>x.TenantId==tenant && x.Id==coupon,ct);
        if(row is null)return Results.NotFound();
        if(!row.RowVersion.SequenceEqual(input.RowVersion))return Results.Conflict();
        row.Enabled=input.Enabled;
        try{await db.SaveChangesAsync(ct);}catch(DbUpdateConcurrencyException){return Results.Conflict();}
        return Results.Ok(new {row.Id,row.Enabled,row.RowVersion});
    }
    private static async Task<IResult> List(Guid tenant,CommercialDbContext db,TenantAccess access,ClaimsPrincipal user,HttpContext http,
        CancellationToken ct,int page=1,int size=50)
    {
        if(!await Allowed(access,user,tenant,ct))return Results.NotFound();
        if(page is <1 or >1000||size is <1 or >100)return Results.BadRequest();
        var rows=await db.Coupons.AsNoTracking().Where(x=>x.TenantId==tenant).OrderByDescending(x=>x.RecordedUtc).ThenBy(x=>x.Id)
            .Skip((page-1)*size).Take(size+1).ToListAsync(ct);
        http.Response.Headers.CacheControl="private, no-store";
        return Results.Ok(new {page,size,hasMore=rows.Count>size,items=rows.Take(size)});
    }
    private static async Task<IResult> Redemptions(Guid tenant,Guid coupon,CommercialDbContext db,TenantAccess access,ClaimsPrincipal user,
        HttpContext http,CancellationToken ct,int page=1,int size=50)
    {
        if(!await Allowed(access,user,tenant,ct))return Results.NotFound();
        if(page is <1 or >1000||size is <1 or >100)return Results.BadRequest();
        if(!await db.Coupons.AnyAsync(x=>x.TenantId==tenant && x.Id==coupon,ct))return Results.NotFound();
        var rows=await db.CouponRedemptions.AsNoTracking().Where(x=>x.TenantId==tenant && x.CouponId==coupon)
            .OrderByDescending(x=>x.RecordedUtc).ThenBy(x=>x.InvoiceId).Skip((page-1)*size).Take(size+1).ToListAsync(ct);
        http.Response.Headers.CacheControl="private, no-store";
        return Results.Ok(new {page,size,hasMore=rows.Count>size,items=rows.Take(size)});
    }
}
