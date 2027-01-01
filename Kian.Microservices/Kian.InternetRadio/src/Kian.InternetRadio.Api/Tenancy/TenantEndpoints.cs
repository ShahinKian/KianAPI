using System.Globalization;
using System.Security.Claims;
using Kian.InternetRadio.DataAccess.Context;
using Kian.InternetRadio.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Api.Tenancy;

// Tenant IDs are Company.PublicId. Personal workspaces use the same Company model.
// Membership is authorized only by the immutable UserId column.
public static class TenantEndpoints
{

    public static void Map(WebApplication app)
    {
        var group = app.MapGroup("/api/v1/tenants").RequireAuthorization().WithTags("Tenant AOD/VOD").RequireRateLimiting("tenant-api");
        TenantModuleEndpoints.Map(group);
        group.MapGet("/", ListTenants);
        group.MapPost("/", CreateTenant).RequireAuthorization("PlatformAdmin");
        group.MapGet("/administration", ListForAdministration).RequireAuthorization("PlatformAdmin");
        group.MapPut("/{tenant:guid}/activation", SetActivation).RequireAuthorization("PlatformAdmin");
        group.MapGet("/{tenant:guid}/members", ListMembers).RequireAuthorization("PlatformAdmin");
        group.MapGet("/{tenant:guid}/member-options", MemberOptions);
        group.MapPost("/{tenant:guid}/members/{userId:long}", GrantMembership).RequireAuthorization("PlatformAdmin");
        group.MapDelete("/{tenant:guid}/members/{userId:long}", RevokeMembership).RequireAuthorization("PlatformAdmin");
        group.MapGet("/{tenant:guid}/centers", ListCenters);
        group.MapPost("/{tenant:guid}/centers", CreateCenter);
        group.MapGet("/{tenant:guid}/centers/{center:guid}/catalog", Catalog);
        group.MapPut("/{tenant:guid}/members/{userId:long}/role", SetRole).RequireAuthorization("PlatformAdmin");
    }

    private static async Task<IResult> ListForAdministration(RadioDbContext db, CancellationToken ct,
        bool? active = null, int page = 1, int size = 25)
    {
        if (page is < 1 or > 100000 || size is < 1 or > 100) return Results.BadRequest();
        var query = db.Companies.AsNoTracking().IgnoreQueryFilters().Where(x => !x.IsDeleted);
        if (active.HasValue) query = query.Where(x => x.IsActive == active.Value);
        return Results.Ok(await query.OrderBy(x => x.Id).Skip((page-1)*size).Take(size)
            .Select(x => new { x.PublicId, x.Name, x.IsActive }).ToListAsync(ct));
    }

    public sealed record ActivationRequest(bool Active);
    private static async Task<IResult> SetActivation(Guid tenant, ActivationRequest input, RadioDbContext db,
        ILogger<TenantMembershipService> logger, ClaimsPrincipal user, CancellationToken ct)
    {
        var row = await db.Companies.IgnoreQueryFilters().SingleOrDefaultAsync(x => x.PublicId == tenant && !x.IsDeleted, ct);
        if (row is null) return Results.NotFound();
        if (row.IsActive == input.Active) return Results.NoContent();
        row.IsActive = input.Active;
        await db.SaveChangesAsync(ct);
        logger.LogInformation("Tenant activation changed: {TenantId}, {Active}, actor {ActorId}",
            tenant, input.Active, user.FindFirst(ClaimTypes.NameIdentifier)?.Value);
        return Results.NoContent();
    }

    private static async Task<IResult> ListTenants(ClaimsPrincipal user, TenantAccess access, CancellationToken ct,
        int page = 1, int size = 25)
    {
        if (page < 1 || page > 100000 || size < 1 || size > 100) return Results.BadRequest();
        return Results.Ok(await access.Companies(user).OrderBy(x => x.Id).Skip((page - 1) * size).Take(size)
            .Select(x => new { x.PublicId, x.Name }).ToListAsync(ct));
    }

    private static async Task<bool> ActiveUser(long userId, CentralSessionValidator identity, HttpContext http, CancellationToken ct)
    {
        var header = http.Request.Headers.Authorization.ToString();
        return userId > 0 && header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase) &&
            await identity.IsActiveUserAsync(userId, header[7..].Trim(), http.Request.Headers.UserAgent.ToString(), ct);
    }

    private static IResult MembershipResult(MembershipOutcome outcome) => outcome switch
    {
        MembershipOutcome.Applied => Results.NoContent(),
        MembershipOutcome.LastOwner => Results.Conflict("Assign another owner before removing the last owner."),
        _ => Results.NotFound()
    };

    private static async Task<IResult> GrantMembership(Guid tenant, long userId, TenantMembershipService membership,
        CentralSessionValidator identity, HttpContext http, CancellationToken ct)
    {
        if (!await ActiveUser(userId, identity, http, ct)) return Results.BadRequest("Active user could not be verified.");
        return MembershipResult(await membership.ChangeAsync(tenant, userId, null, true, ct));
    }

    private static async Task<IResult> RevokeMembership(Guid tenant, long userId, TenantMembershipService membership, CancellationToken ct)
    {
        if (userId <= 0) return Results.BadRequest();
        return MembershipResult(await membership.ChangeAsync(tenant, userId, null, false, ct));
    }

    private static async Task<IResult> ListCenters(Guid tenant, ClaimsPrincipal user, TenantAccess access, CancellationToken ct,
        int page = 1, int size = 25)
    {
        if (page < 1 || page > 100000 || size < 1 || size > 100) return Results.BadRequest();
        if (!await access.Companies(user).AnyAsync(x => x.PublicId == tenant, ct)) return Results.NotFound();
        return Results.Ok(await access.Centers(user, tenant).OrderBy(x => x.Id).Skip((page - 1) * size).Take(size)
            .Select(x => new { x.PublicId, x.Name, x.Description, x.VodType }).ToListAsync(ct));
    }

    public sealed record TenantRequest(string Name, string Description, long OwnerUserId = 0, string[]? Modules = null);

    private static async Task<IResult> CreateTenant(TenantRequest request, RadioDbContext db, CentralSessionValidator identity, HttpContext http, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.Name) || request.Name.Length > 100 ||
            request.Description is null || request.Description.Length > 1000)
            return Results.BadRequest();
        var mask = TenantModulePolicy.All;
        if (request.Modules is not null && !TenantModulePolicy.TryMask(request.Modules, out mask))
            return Results.BadRequest("Invalid module selection.");
        var ownerUserId = request.OwnerUserId;
        if (ownerUserId == 0 && !long.TryParse(http.User.FindFirst(ClaimTypes.NameIdentifier)?.Value, CultureInfo.InvariantCulture, out ownerUserId))
            return Results.BadRequest("Active initial owner is required.");
        if (!await ActiveUser(ownerUserId, identity, http, ct)) return Results.BadRequest("Active initial owner is required.");
        var tenant = new Company { PublicId = Guid.NewGuid(), Name = request.Name.Trim(), Description = request.Description,
            IsActive = true, Logo = "", Url = "", ModuleMask = mask,
            CompanyUsers = new List<CompanyUser> { TenantMembershipService.NewMember(ownerUserId, "Owner") } };
        db.Companies.Add(tenant);
        await db.SaveChangesAsync(ct);
        return Results.Created("/api/v1/tenants/", new { tenant.PublicId, tenant.Name });
    }

    private static async Task<IResult> ListMembers(Guid tenant, RadioDbContext db, ClaimsPrincipal user,
        TenantAccess access, CancellationToken ct, int page = 1, int size = 25)
    {
        if (page < 1 || page > 100000 || size < 1 || size > 100) return Results.BadRequest();
        var company = await access.Companies(user).SingleOrDefaultAsync(x => x.PublicId == tenant, ct);
        if (company is null) return Results.NotFound();
        return Results.Ok(await db.CompanyUsers.AsNoTracking().Where(x => x.CompanyId == company.Id && x.UserId != null)
            .OrderBy(x => x.Id).Skip((page - 1) * size).Take(size)
            .Select(x => new { x.UserId, x.TenantRole, x.JoinedAtDate }).ToListAsync(ct));
    }

    // Tenant-owner lookup used by forms; do not expose the global identity directory.
    private static async Task<IResult> MemberOptions(Guid tenant, RadioDbContext db, ClaimsPrincipal user,
        TenantAccess access, HttpContext http, CancellationToken ct, string? search = null, int page = 1, int size = 25)
    {
        http.Response.Headers.CacheControl = "private, no-store";
        if (page is < 1 or > 100000 || size is < 1 or > 100 || search?.Length > 100) return Results.BadRequest();
        var company = await access.Companies(user, true).SingleOrDefaultAsync(x => x.PublicId == tenant, ct);
        if (company is null) return Results.NotFound();
        var query = db.CompanyUsers.AsNoTracking().Where(x => x.CompanyId == company.Id && x.UserId != null);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            if (long.TryParse(term, NumberStyles.None, CultureInfo.InvariantCulture, out var id) && id > 0)
                query = query.Where(x => x.UserId == id || (x.Username != null && x.Username.Contains(term)));
            else
                query = query.Where(x => x.Username != null && x.Username.Contains(term));
        }
        return Results.Ok(await query.OrderBy(x => x.Id).Skip((page - 1) * size).Take(size)
            .Select(x => new { x.UserId, x.Username, x.TenantRole }).ToListAsync(ct));
    }

    public sealed record RoleRequest(string Role);

    private static async Task<IResult> SetRole(Guid tenant, long userId, RoleRequest request,
        TenantMembershipService membership, CentralSessionValidator identity, HttpContext http, CancellationToken ct)
    {
        if (request.Role is not ("Owner" or "Editor" or "Viewer") || userId <= 0) return Results.BadRequest();
        if (string.Equals(request.Role, "Owner", StringComparison.Ordinal) && !await ActiveUser(userId, identity, http, ct))
            return Results.BadRequest("Active owner could not be verified.");
        return MembershipResult(await membership.ChangeAsync(tenant, userId, request.Role, false, ct));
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

    private static async Task<IResult> Catalog(Guid tenant, Guid center, RadioDbContext db, ClaimsPrincipal user, TenantAccess access,
        CancellationToken ct, int page = 1, int size = 25)
    {
        if (page < 1 || page > 100000 || size < 1 || size > 100) return Results.BadRequest();
        var allowed = access.Centers(user, tenant).Where(x => x.PublicId == center);
        if (!await allowed.AnyAsync(ct)) return Results.NotFound();
        var singles = db.SingleContents.AsNoTracking().Where(x => allowed.Any(v => v.Id == x.VodCenterId) && x.IsActive && !x.IsDeleted)
            .Select(x => new { x.PublicId, x.Title, x.Description, x.MediaType, x.UploadDate, Kind = "single" });
        var series = db.SeriesContents.AsNoTracking().Where(x => allowed.Any(v => v.Id == x.VodCenterId) && x.IsActive && !x.IsDeleted)
            .Select(x => new { x.PublicId, x.Title, x.Description, x.MediaType, x.UploadDate, Kind = "series" });
        var items = await singles.Concat(series).OrderByDescending(x => x.UploadDate).ThenBy(x => x.PublicId)
            .Skip((page - 1) * size).Take(size).ToListAsync(ct);
        return Results.Ok(new { page, size, items });
    }
}
