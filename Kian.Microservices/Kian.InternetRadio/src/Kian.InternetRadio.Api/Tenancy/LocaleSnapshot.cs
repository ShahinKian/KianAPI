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
