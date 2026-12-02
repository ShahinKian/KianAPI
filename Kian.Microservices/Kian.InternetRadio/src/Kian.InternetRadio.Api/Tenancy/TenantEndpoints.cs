using System.Globalization;
using System.Security.Claims;
using Kian.InternetRadio.DataAccess.Context;
using Kian.InternetRadio.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Api.Tenancy;

// Tenant IDs are Company.PublicId. Personal workspaces use the same Company model.
// Membership uses an immutable identity ID, encoded in the existing membership column
// until an explicit, reviewed database migration introduces a dedicated UserId column.
public static class TenantEndpoints
{
    private static string MemberKey(long id) => "uid:" + id.ToString(CultureInfo.InvariantCulture);
    private static string CurrentMember(ClaimsPrincipal user) =>
        MemberKey(long.Parse(user.FindFirst(ClaimTypes.NameIdentifier)!.Value, CultureInfo.InvariantCulture));

    private static IQueryable<Company> VisibleCompanies(RadioDbContext db, ClaimsPrincipal user)
    {
        var companies = db.Companies.AsNoTracking().Where(x => x.IsActive && !x.IsDeleted);
        if (user.IsInRole("Admin")) return companies;
        var key = CurrentMember(user);
        return companies.Where(x => x.CompanyUsers.Any(m => m.Username == key));
    }

    private static IQueryable<VodCenter> VisibleCenters(RadioDbContext db, ClaimsPrincipal user, Guid tenant) =>
        db.VodCenters.AsNoTracking().Where(x => x.IsActive && !x.IsDeleted &&
            VisibleCompanies(db, user).Any(t => t.Id == x.CompanyId && t.PublicId == tenant));

    public static void Map(WebApplication app)
    {
        var group = app.MapGroup("/api/v1/tenants").RequireAuthorization().WithTags("Tenant AOD/VOD");
        group.MapGet("/", ListTenants);
        group.MapPost("/{tenant:guid}/members/{userId:long}", GrantMembership).RequireAuthorization("PlatformAdmin");
        group.MapDelete("/{tenant:guid}/members/{userId:long}", RevokeMembership).RequireAuthorization("PlatformAdmin");
        group.MapGet("/{tenant:guid}/centers", ListCenters);
        group.MapPost("/{tenant:guid}/centers", CreateCenter).RequireAuthorization("PlatformAdmin");
        group.MapGet("/{tenant:guid}/centers/{center:guid}/catalog", Catalog);
    }

    private static async Task<IResult> ListTenants(RadioDbContext db, ClaimsPrincipal user, CancellationToken ct,
        int page = 1, int size = 25)
    {
        if (page < 1 || page > 100000 || size < 1 || size > 100) return Results.BadRequest();
        return Results.Ok(await VisibleCompanies(db, user).OrderBy(x => x.Id).Skip((page - 1) * size).Take(size)
            .Select(x => new { x.PublicId, x.Name }).ToListAsync(ct));
    }

    private static async Task<IResult> GrantMembership(Guid tenant, long userId, RadioDbContext db, CancellationToken ct)
    {
        if (userId <= 0) return Results.BadRequest();
        var company = await db.Companies.SingleOrDefaultAsync(x => x.PublicId == tenant && x.IsActive && !x.IsDeleted, ct);
        if (company is null) return Results.NotFound();
        var key = MemberKey(userId);
        await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, ct);
        if (!await db.CompanyUsers.AnyAsync(x => x.CompanyId == company.Id && x.Username == key, ct))
        {
            db.CompanyUsers.Add(new CompanyUser { PublicId = Guid.NewGuid(), CompanyId = company.Id,
                Username = key, JoinedAtDate = DateTimeOffset.UtcNow });
            await db.SaveChangesAsync(ct);
        }
        await tx.CommitAsync(ct);
        return Results.NoContent();
    }

    private static async Task<IResult> RevokeMembership(Guid tenant, long userId, RadioDbContext db, CancellationToken ct)
    {
        if (userId <= 0) return Results.BadRequest();
        var key = MemberKey(userId);
        await db.CompanyUsers.Where(x => x.Company.PublicId == tenant && x.Username == key).ExecuteDeleteAsync(ct);
        return Results.NoContent();
    }

    private static async Task<IResult> ListCenters(Guid tenant, RadioDbContext db, ClaimsPrincipal user, CancellationToken ct,
        int page = 1, int size = 25)
    {
        if (page < 1 || page > 100000 || size < 1 || size > 100) return Results.BadRequest();
        if (!await VisibleCompanies(db, user).AnyAsync(x => x.PublicId == tenant, ct)) return Results.NotFound();
        return Results.Ok(await VisibleCenters(db, user, tenant).OrderBy(x => x.Id).Skip((page - 1) * size).Take(size)
            .Select(x => new { x.PublicId, x.Name, x.Description, x.VodType }).ToListAsync(ct));
    }

    public sealed record CreateCenterRequest(string Name, string Description, VodType VodType);

    private static async Task<IResult> CreateCenter(Guid tenant, CreateCenterRequest request, RadioDbContext db,
        ClaimsPrincipal user, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.Name) || request.Name.Length > 200 ||
            request.Description is null || request.Description.Length > 1000 || !Enum.IsDefined(request.VodType))
            return Results.BadRequest();
        var company = await VisibleCompanies(db, user).SingleOrDefaultAsync(x => x.PublicId == tenant, ct);
        if (company is null) return Results.NotFound();
        var center = new VodCenter { PublicId = Guid.NewGuid(), CompanyId = company.Id, Name = request.Name.Trim(),
            Description = request.Description, VodType = request.VodType, IsActive = true };
        db.VodCenters.Add(center);
        await db.SaveChangesAsync(ct);
        return Results.Created($"/api/v1/tenants/{tenant}/centers", new { center.PublicId, center.Name, center.VodType });
    }

    private static async Task<IResult> Catalog(Guid tenant, Guid center, RadioDbContext db, ClaimsPrincipal user,
        CancellationToken ct, int page = 1, int size = 25)
    {
        if (page < 1 || page > 100000 || size < 1 || size > 100) return Results.BadRequest();
        var allowed = await VisibleCenters(db, user, tenant).SingleOrDefaultAsync(x => x.PublicId == center, ct);
        if (allowed is null) return Results.NotFound();
        var singles = db.SingleContents.AsNoTracking().Where(x => x.VodCenterId == allowed.Id && x.IsActive && !x.IsDeleted)
            .Select(x => new { x.PublicId, x.Title, x.Description, x.MediaType, x.UploadDate, Kind = "single" });
        var series = db.SeriesContents.AsNoTracking().Where(x => x.VodCenterId == allowed.Id && x.IsActive && !x.IsDeleted)
            .Select(x => new { x.PublicId, x.Title, x.Description, x.MediaType, x.UploadDate, Kind = "series" });
        var items = await singles.Concat(series).OrderByDescending(x => x.UploadDate).ThenBy(x => x.PublicId)
            .Skip((page - 1) * size).Take(size).ToListAsync(ct);
        return Results.Ok(new { page, size, items });
    }
}
