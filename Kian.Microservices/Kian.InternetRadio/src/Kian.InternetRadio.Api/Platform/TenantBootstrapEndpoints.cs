#nullable enable
using System.Security.Claims;
using Kian.Core.Globalization;
using Kian.InternetRadio.Api.Tenancy;
using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
namespace Kian.InternetRadio.Api.Platform;
internal static class TenantBootstrapEndpoints
{
    internal static void Map(WebApplication app)=>app.MapGet("/api/v1/tenants/{tenant:guid}/bootstrap",Read)
        .RequireAuthorization().RequireRateLimiting("tenant-api");
    private static async Task<IResult> Read(Guid tenant,TenantAccess access,ClaimsPrincipal user,HttpContext http,CancellationToken ct,string? culture=null)
    {
        http.Response.Headers.CacheControl="private, no-store";
        var company = await access.Companies(user).Where(x => x.PublicId == tenant)
            .Select(x => new { x.ModuleMask }).SingleOrDefaultAsync(ct);
        if (company is null) return Results.NotFound();
        var entitlements = TenantModulePolicy.Flags(company.ModuleMask);
        if(culture is not null&&LocalePolicy.CanonicalCulture(culture) is null)return Results.BadRequest();
        var owner=await access.Companies(user,true).AnyAsync(x=>x.PublicId==tenant,ct);
        var services=http.RequestServices;
        var available=services.GetRequiredService<IServiceProviderIsService>();
        var profile=services.GetService<TenantProfileDbContext>();
        var portal=services.GetService<PortalDbContext>();
        var settings=profile is null?null:await profile.Localizations.AsNoTracking().SingleOrDefaultAsync(x=>x.TenantId==tenant,ct);
        var legacy=profile is null||settings is not null?null:await profile.Profiles.AsNoTracking().SingleOrDefaultAsync(x=>x.TenantId==tenant,ct);
        var fallback=settings?.DefaultCulture??LocalePolicy.CanonicalCulture(legacy?.Locale)??"fa-IR";
        var supported=settings is null?new List<string>{fallback}:await profile!.Locales.AsNoTracking().Where(x=>x.TenantId==tenant).OrderBy(x=>x.Culture).Select(x=>x.Culture).ToListAsync(ct);
        if(supported.Count==0)supported.Add(fallback);
        var resolved=LocalePolicy.Resolve(culture,supported,fallback);
        var branding=portal is null?null:await portal.Portals.AsNoTracking().SingleOrDefaultAsync(x=>x.TenantId==tenant,ct);
        var library=entitlements["library"]&&available.IsService(typeof(LibraryDbContext));
        var streaming=entitlements["streaming"]&&available.IsService(typeof(StreamingDbContext));
        return Results.Ok(new{contractVersion=1,tenantId=tenant,roleHints=new{owner,platformAdmin=user.IsInRole("Admin")},
            branding=branding is null?null:new{branding.Title,theme=PortalEndpoints.SafeTheme(branding.ThemeJson)},
            localization=new{defaultCulture=fallback,culture=resolved,direction=LocalePolicy.Direction(resolved),supportedCultures=supported,
                timeZoneId=settings?.TimeZoneId??legacy?.TimeZoneId??"Asia/Tehran",currency=settings?.Currency,calendar=settings?.Calendar,configured=settings is not null},
            modules=new{library,streaming,broadcast=streaming,learning=entitlements["learning"]&&library&&available.IsService(typeof(LearningDbContext)),
                media=entitlements["media"]&&library&&available.IsService(typeof(MediaAssetDbContext))&&available.IsService(typeof(Kian.InternetRadio.Api.Platform.Infrastructure.IPrivateMediaStore)),
                advertising=entitlements["advertising"]&&available.IsService(typeof(AdvertisingDbContext)),commercial=entitlements["commercial"]&&available.IsService(typeof(CommercialDbContext)),
                portal=entitlements["portal"]&&portal is not null,tenantProfile=entitlements["tenantProfile"]&&profile is not null,accessControl=entitlements["accessControl"]&&available.IsService(typeof(AccessControlDbContext)),notifications=entitlements["notifications"]&&available.IsService(typeof(NotificationDbContext))},
            entitlements, moduleFlagsAreDeploymentHints=true,onlineCheckoutAvailable=false});
    }
}
