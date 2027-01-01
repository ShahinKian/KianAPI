using System.Security.Claims;
using Kian.InternetRadio.DataAccess.Context;
using Kian.InternetRadio.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Api.Tenancy;

public sealed class TenantAccess(RadioDbContext db)
{
    public IQueryable<Company> Companies(ClaimsPrincipal user, bool requireOwner = false)
    {
        var query = db.Companies.AsNoTracking().Where(x => x.IsActive && !x.IsDeleted);
        if (user.Identity?.IsAuthenticated != true ||
            !long.TryParse(user.FindFirst(ClaimTypes.NameIdentifier)?.Value, System.Globalization.CultureInfo.InvariantCulture, out var userId) || userId <= 0)
            return query.Where(x => false);
        if (user.IsInRole("Admin")) return query;
        return requireOwner
            ? query.Where(x => x.CompanyUsers.Any(m => m.UserId == userId && m.TenantRole == "Owner"))
            : query.Where(x => x.CompanyUsers.Any(m => m.UserId == userId));
    }

    // Explicit membership even for platform administrators; use only for endpoints
    // whose contract intentionally does not allow the global administrator bypass.
    public IQueryable<Company> MemberCompanies(ClaimsPrincipal user)
    {
        var query = db.Companies.AsNoTracking().Where(x => x.IsActive && !x.IsDeleted);
        if (user.Identity?.IsAuthenticated != true ||
            !long.TryParse(user.FindFirst(ClaimTypes.NameIdentifier)?.Value, System.Globalization.CultureInfo.InvariantCulture, out var userId) || userId <= 0)
            return query.Where(x => false);
        return query.Where(x => x.CompanyUsers.Any(m => m.UserId == userId));
    }

    public IQueryable<VodCenter> Centers(ClaimsPrincipal user, Guid tenant, bool requireOwner = false) =>
        db.VodCenters.AsNoTracking().Where(x => x.IsActive && !x.IsDeleted &&
            Companies(user, requireOwner).Any(t => t.Id == x.CompanyId && t.PublicId == tenant));
}
