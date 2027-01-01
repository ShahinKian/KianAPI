#nullable enable
using System.Globalization;
using System.Security.Claims;
using Kian.Core.Globalization;
using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Api.Tenancy;

internal sealed record LocaleSnapshot(string DefaultCulture,IReadOnlyCollection<string> Supported,string? Preference)
{
    public static async Task<LocaleSnapshot> ReadAsync(TenantProfileDbContext db,Guid tenant,long actor,CancellationToken ct)
    {
        await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
        var settings=await db.Localizations.AsNoTracking().SingleOrDefaultAsync(x=>x.TenantId==tenant,ct);
        var fallback=LocalePolicy.CanonicalCulture(settings?.DefaultCulture);
        if(fallback is null)
        {
            var legacy=await db.Profiles.AsNoTracking().Where(x=>x.TenantId==tenant).Select(x=>x.Locale).SingleOrDefaultAsync(ct);
            fallback=LocalePolicy.CanonicalCulture(legacy)??"fa-IR";
        }
        var supported=settings is null?new List<string>{fallback}:await db.Locales.AsNoTracking()
            .Where(x=>x.TenantId==tenant).Select(x=>x.Culture).ToListAsync(ct);
        var preference=await db.UserLocalePreferences.AsNoTracking().Where(x=>x.TenantId==tenant && x.UserId==actor)
            .Select(x=>x.Culture).SingleOrDefaultAsync(ct);
        await tx.CommitAsync(ct);
        return new LocaleSnapshot(fallback,supported,preference);
    }
}

public sealed class TenantLocalizationMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext context)
    {
        if(context.User.Identity?.IsAuthenticated!=true ||
            !long.TryParse(context.User.FindFirst(ClaimTypes.NameIdentifier)?.Value, System.Globalization.CultureInfo.InvariantCulture,out var actor) || actor<=0 ||
            !Guid.TryParse(context.Request.RouteValues["tenant"]?.ToString(),out var tenant))
        { await next(context); return; }
        var db=context.RequestServices.GetService<TenantProfileDbContext>();
        if(db is null) { await next(context); return; }
        var access=context.RequestServices.GetRequiredService<TenantAccess>();
        if(!await access.Companies(context.User).AnyAsync(x=>x.PublicId==tenant,context.RequestAborted))
        { await next(context); return; }
        var snapshot=await LocaleSnapshot.ReadAsync(db,tenant,actor,context.RequestAborted);
        var header=context.Request.Headers.AcceptLanguage.ToString();
        var requested=header.Length<=1024 && Microsoft.Net.Http.Headers.StringWithQualityHeaderValue.TryParseList(
            new[]{header},out var values)
            ? values.Where(x=>(x.Quality??1)>0).OrderByDescending(x=>x.Quality??1).Select(x=>x.Value.ToString()).Take(16).ToArray()
            : Array.Empty<string>();
        var culture=LocalePolicy.Negotiate(snapshot.Preference,requested,snapshot.Supported,snapshot.DefaultCulture);
        var previous=CultureInfo.CurrentUICulture;
        // Keep CurrentCulture unchanged: machine-readable numbers and dates must not change.
        CultureInfo.CurrentUICulture=CultureInfo.GetCultureInfo(culture);
        context.Items["Kian.ResolvedCulture"]=culture;
        context.Response.OnStarting(()=>
        {
            context.Response.Headers["X-Kian-Culture"]=culture;
            return Task.CompletedTask;
        });
        try { await next(context); }
        finally { CultureInfo.CurrentUICulture=previous; }
    }
}
