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
    public static void Map(WebApplication app)
    {
        var group = app.MapGroup("/api/v1/tenants").RequireAuthorization().WithTags("Tenant AOD/VOD");
        group.MapGet("/", ListTenants);
        group.MapPost("/{tenant:guid}/members/{userId:long}", GrantMembership).RequireAuthorization("PlatformAdmin");
        group.MapDelete("/{tenant:guid}/members/{userId:long}", RevokeMembership).RequireAuthorization("PlatformAdmin");
        group.MapGet("/{tenant:guid}/centers", ListCenters);
        group.MapPost("/{tenant:guid}/centers", CreateCenter);
        group.MapGet("/{tenant:guid}/centers/{center:guid}/catalog", Catalog);
        group.MapPut("/{tenant:guid}/members/{userId:long}/role", SetRole).RequireAuthorization("PlatformAdmin");
    }

    private static async Task<IResult> ListTenants(RadioDbContext db, ClaimsPrincipal user, TenantAccess access, CancellationToken ct,
        int page = 1, int size = 25)
    {
        if (page < 1 || page > 100000 || size < 1 || size > 100) return Results.BadRequest();
        return Results.Ok(await access.Companies(user).OrderBy(x => x.Id).Skip((page - 1) * size).Take(size)
            .Select(x => new { x.PublicId, x.Name }).ToListAsync(ct));
    }

    private static async Task<IResult> GrantMembership(Guid tenant, long userId, RadioDbContext db, ClaimsPrincipal user, TenantAccess access, CancellationToken ct)
    {
        if (userId <= 0) return Results.BadRequest();
        var company = await access.Companies(user).SingleOrDefaultAsync(x => x.PublicId == tenant, ct);
        if (company is null) return Results.NotFound();
        var key = MemberKey(userId);
        var strategy = db.Database.CreateExecutionStrategy();
        await strategy.ExecuteAsync(async () =>
        {
            db.ChangeTracker.Clear();
            await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, ct);
            if (!await db.CompanyUsers.AnyAsync(x => x.CompanyId == company.Id && x.UserId == userId, ct))
            {
                db.CompanyUsers.Add(new CompanyUser { PublicId = Guid.NewGuid(), CompanyId = company.Id,
                    UserId = userId, Username = key, TenantRole = "Viewer", JoinedAtDate = DateTimeOffset.UtcNow });
                await db.SaveChangesAsync(ct);
            }
            await tx.CommitAsync(ct);
        });
        return Results.NoContent();
    }

    private static async Task<IResult> RevokeMembership(Guid tenant, long userId, RadioDbContext db, CancellationToken ct)
    {
        if (userId <= 0) return Results.BadRequest();
        var company = await access.Companies(user).SingleOrDefaultAsync(x => x.PublicId == tenant, ct);
        if (company is null) return Results.NotFound();
        await db.CompanyUsers.Where(x => x.CompanyId == company.Id && x.UserId == userId).ExecuteDeleteAsync(ct);
        return Results.NoContent();
    }

    private static async Task<IResult> ListCenters(Guid tenant, RadioDbContext db, ClaimsPrincipal user, CancellationToken ct,
        int page = 1, int size = 25)
    {
        if (page < 1 || page > 100000 || size < 1 || size > 100) return Results.BadRequest();
        if (!await access.Companies(user).AnyAsync(x => x.PublicId == tenant, ct)) return Results.NotFound();
        return Results.Ok(await access.Centers(user, tenant).OrderBy(x => x.Id).Skip((page - 1) * size).Take(size)
            .Select(x => new { x.PublicId, x.Name, x.Description, x.VodType }).ToListAsync(ct));
    }

    public sealed record RoleRequest(string Role);

    private static async Task<IResult> SetRole(Guid tenant, long userId, RoleRequest request, RadioDbContext db,
        ClaimsPrincipal user, TenantAccess access, CancellationToken ct)
    {
        if (request.Role is not ("Owner" or "Editor" or "Viewer")) return Results.BadRequest();
        var company = await access.Companies(user).SingleOrDefaultAsync(x => x.PublicId == tenant, ct);
        if (company is null) return Results.NotFound();
        var updated = await db.CompanyUsers.Where(x => x.CompanyId == company.Id && x.UserId == userId)
            .ExecuteUpdateAsync(setters => setters.SetProperty(x => x.TenantRole, request.Role), ct);
        return updated == 0 ? Results.NotFound() : Results.NoContent();
    }

    public sealed record CreateCenterRequest(string Name, string Description, VodType VodType);

    private static async Task<IResult> CreateCenter(Guid tenant, CreateCenterRequest request, RadioDbContext db,
        ClaimsPrincipal user, TenantAccess access, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.Name) || request.Name.Length > 200 ||
            request.Description is null || request.Description.Length > 1000 || !Enum.IsDefined(request.VodType))
            return Results.BadRequest();
        var company = await access.Companies(user, requireOwner: true).SingleOrDefaultAsync(x => x.PublicId == tenant, ct);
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
        var allowed = await access.Centers(user, tenant).SingleOrDefaultAsync(x => x.PublicId == center, ct);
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
