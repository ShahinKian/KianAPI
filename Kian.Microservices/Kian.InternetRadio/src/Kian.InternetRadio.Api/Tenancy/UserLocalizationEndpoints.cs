#nullable enable
using System.Security.Claims;
using Kian.Core.Globalization;
using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Api.Tenancy;
public static class UserLocalizationEndpoints
{
    public static void Map(RouteGroupBuilder group)
    {
        group.MapGet("/me",Read);
        group.MapPut("/me",Save);
        PlaybackPreferenceEndpoints.Map(group);
    }
    private static long Actor(ClaimsPrincipal user)=>long.TryParse(user.FindFirst(ClaimTypes.NameIdentifier)?.Value, System.Globalization.CultureInfo.InvariantCulture,out var id)?id:0;
    private static async Task<IResult> Read(Guid tenant,TenantProfileDbContext db,TenantAccess access,ClaimsPrincipal user,HttpContext http,CancellationToken ct)
    {
        var actor=Actor(user);
        if(actor<=0 || !await access.Companies(user).AnyAsync(x=>x.PublicId==tenant,ct)) return LocalizedProblem.Error("not_found",Results.NotFound());
        var row=await db.UserLocalePreferences.AsNoTracking().SingleOrDefaultAsync(x=>x.TenantId==tenant && x.UserId==actor,ct);
        http.Response.Headers.CacheControl="private, no-store";
        return Results.Ok(new {preferredCulture=row?.Culture,rowVersion=row?.RowVersion,resolvedCulture=http.Items["Kian.ResolvedCulture"]});
    }
    public sealed record PreferenceRequest(string? Culture,byte[]? RowVersion);
    private static async Task<IResult> Save(Guid tenant,PreferenceRequest input,TenantProfileDbContext db,TenantAccess access,
        ClaimsPrincipal user,HttpContext http,CancellationToken ct)
    {
        var actor=Actor(user);
        if(actor<=0 || !await access.Companies(user).AnyAsync(x=>x.PublicId==tenant,ct)) return LocalizedProblem.Error("not_found",Results.NotFound());
        var canonical=LocalePolicy.CanonicalCulture(input.Culture);
        if((input.Culture is not null && canonical is null) || (input.RowVersion is not null && input.RowVersion.Length!=8)) return LocalizedProblem.Error("invalid_request",Results.BadRequest());
        await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
        if(canonical is not null)
        {
            var configured=await db.Localizations.AnyAsync(x=>x.TenantId==tenant,ct);
            if(configured)
            {
                if(!await db.Locales.AnyAsync(x=>x.TenantId==tenant && x.Culture==canonical,ct)) return LocalizedProblem.Error("culture_not_enabled",Results.BadRequest());
            }
            else
            {
                var legacy=await db.Profiles.Where(x=>x.TenantId==tenant).Select(x=>x.Locale).SingleOrDefaultAsync(ct);
                if(!string.Equals(canonical, (LocalePolicy.CanonicalCulture(legacy)??"fa-IR"), StringComparison.Ordinal)) return LocalizedProblem.Error("culture_not_enabled",Results.BadRequest());
            }
        }
        var row=await db.UserLocalePreferences.SingleOrDefaultAsync(x=>x.TenantId==tenant && x.UserId==actor,ct);
        if(row is null && input.RowVersion is not null || row is not null && (input.RowVersion is null || !row.RowVersion.SequenceEqual(input.RowVersion)))
            return LocalizedProblem.Error("conflict",Results.Conflict());
        if(canonical is null)
        {
            if(row is not null) db.UserLocalePreferences.Remove(row);
        }
        else
        {
            if(row is null) { row=new UserLocalePreference{TenantId=tenant,UserId=actor}; db.UserLocalePreferences.Add(row); }
            row.Culture=canonical; row.UpdatedUtc=DateTimeOffset.UtcNow;
        }
        try { await db.SaveChangesAsync(ct); await tx.CommitAsync(ct); }
        catch(DbUpdateException) { return LocalizedProblem.Error("conflict",Results.Conflict()); }
        http.Response.Headers.CacheControl="private, no-store";
        return Results.Ok(new {preferredCulture=canonical,rowVersion=canonical is null?null:row?.RowVersion});
    }
}
