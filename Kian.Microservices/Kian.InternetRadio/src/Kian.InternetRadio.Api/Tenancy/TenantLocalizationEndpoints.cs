#nullable enable
using System.Security.Claims;
using Kian.Core.Globalization;
using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Api.Tenancy;

public static class TenantLocalizationEndpoints
{
    public static void Map(WebApplication app)
    {
        var g=app.MapGroup("/api/v1/tenants/{tenant:guid}/localization").RequireAuthorization().RequireRateLimiting("tenant-api");
        g.MapGet("/",Read);
        g.MapPut("/",Save);
        UserLocalizationEndpoints.Map(g);
    }
    private static Task<bool> Allowed(TenantAccess access,ClaimsPrincipal user,Guid tenant,CancellationToken ct,bool owner=false)=>
        access.Companies(user,owner).AnyAsync(x=>x.PublicId==tenant,ct);

    private static async Task<IResult> Read(Guid tenant,TenantProfileDbContext db,TenantAccess access,ClaimsPrincipal user,
        HttpContext http,CancellationToken ct,string? culture=null)
    {
        if(!await Allowed(access,user,tenant,ct)) return LocalizedProblem.Error("not_found",Results.NotFound());
        if(culture is not null && LocalePolicy.CanonicalCulture(culture) is null) return LocalizedProblem.Error("invalid_request",Results.BadRequest());
        await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
        var row=await db.Localizations.AsNoTracking().SingleOrDefaultAsync(x=>x.TenantId==tenant,ct);
        var profile=row is null?await db.Profiles.AsNoTracking().SingleOrDefaultAsync(x=>x.TenantId==tenant,ct):null;
        var fallback=row?.DefaultCulture ?? LocalePolicy.CanonicalCulture(profile?.Locale) ?? "fa-IR";
        var zone=row?.TimeZoneId ?? profile?.TimeZoneId ?? "Asia/Tehran";
        var supported=row is null?new List<string>{fallback}:await db.Locales.AsNoTracking().Where(x=>x.TenantId==tenant)
            .OrderBy(x=>x.Culture).Select(x=>x.Culture).ToListAsync(ct);
        var resolved=LocalePolicy.Resolve(culture,supported,fallback);
        await tx.CommitAsync(ct);
        http.Response.Headers.CacheControl="private, no-store";
        return Results.Ok(new {defaultCulture=fallback,culture=resolved,direction=LocalePolicy.Direction(resolved),
            supportedCultures=supported,timeZoneId=zone,currency=row?.Currency,calendar=row?.Calendar,
            configured=row is not null,rowVersion=row?.RowVersion});
    }

    public sealed record SettingsRequest(string DefaultCulture,string[] SupportedCultures,string TimeZoneId,
        string Currency,string Calendar,byte[]? RowVersion);
    private static async Task<IResult> Save(Guid tenant,SettingsRequest input,TenantProfileDbContext db,TenantAccess access,
        ClaimsPrincipal user,CancellationToken ct)
    {
        if(!await Allowed(access,user,tenant,ct,true)) return LocalizedProblem.Error("not_found",Results.NotFound());
        var fallback=LocalePolicy.CanonicalCulture(input.DefaultCulture);
        if(fallback is null || input.SupportedCultures is null || input.SupportedCultures.Length is <1 or >32 ||
            !LocalePolicy.ValidTimeZone(input.TimeZoneId) || !LocalePolicy.ValidCurrency(input.Currency) ||
            !LocalePolicy.ValidCalendar(input.Calendar) || (input.RowVersion is not null && input.RowVersion.Length!=8))
            return LocalizedProblem.Error("invalid_request",Results.BadRequest());
        var cultures=input.SupportedCultures.Select(LocalePolicy.CanonicalCulture).ToArray();
        if(cultures.Any(x=>x is null) || cultures.Distinct(StringComparer.OrdinalIgnoreCase).Count()!=cultures.Length ||
            !cultures.Contains(fallback,StringComparer.OrdinalIgnoreCase)) return LocalizedProblem.Error("invalid_request",Results.BadRequest());
        await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
        var row=await db.Localizations.SingleOrDefaultAsync(x=>x.TenantId==tenant,ct);
        if(row is null)
        {
            if(input.RowVersion is not null) return LocalizedProblem.Error("version_conflict",Results.Conflict());
            row=new TenantLocalization{TenantId=tenant};
            db.Localizations.Add(row);
        }
        else if(input.RowVersion is null || !row.RowVersion.SequenceEqual(input.RowVersion)) return LocalizedProblem.Error("version_conflict",Results.Conflict());
        row.DefaultCulture=fallback; row.TimeZoneId=input.TimeZoneId; row.Currency=input.Currency;
        row.Calendar=input.Calendar; row.UpdatedUtc=DateTimeOffset.UtcNow;
        try
        {
            await db.Locales.Where(x=>x.TenantId==tenant).ExecuteDeleteAsync(ct);
            await db.Locales.AddRangeAsync(cultures.Select(x=>new TenantLocale{TenantId=tenant,Culture=x!}),ct);
            await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
        }
        catch(DbUpdateException) { return LocalizedProblem.Error("conflict",Results.Conflict()); }
        return Results.Ok(new {row.RowVersion,row.UpdatedUtc});
    }
}
