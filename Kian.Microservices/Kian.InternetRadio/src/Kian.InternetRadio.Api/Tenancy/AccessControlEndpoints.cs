using System.Security.Claims;
using Kian.InternetRadio.DataAccess.Context;
using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Api.Tenancy;

public static class AccessControlEndpoints
{
    public static void Map(WebApplication app)
    {
        var g = app.MapGroup("/api/v1/tenants/{tenant:guid}/access").RequireAuthorization().RequireRateLimiting("tenant-api");
        g.MapGet("/permissions", ListPermissions);
        g.MapGet("/roles", ListRoles);
        g.MapPost("/roles", CreateRole);
        g.MapPut("/roles/{role:guid}/permissions", SetPermissions);
        g.MapPost("/assignments", Assign);
        g.MapGet("/assignments", ListAssignments);
        g.MapDelete("/assignments/{assignment:guid}", Revoke);
        g.MapGet("/audit", Audit);
    }

    private static long Uid(ClaimsPrincipal user) =>
        long.TryParse(user.FindFirst(ClaimTypes.NameIdentifier)?.Value, System.Globalization.CultureInfo.InvariantCulture, out var uid) ? uid : 0;

    private static Task<bool> Own(TenantAccess access, ClaimsPrincipal user, Guid tenant, CancellationToken ct) =>
        access.Companies(user, true).AnyAsync(x => x.PublicId == tenant, ct);

    private static void Log(AccessControlDbContext db, Guid tenant, ClaimsPrincipal user, string action, Guid resource, long? subject = null) =>
        db.Audit.Add(new TenantSecurityAudit { TenantId = tenant, ActorId = Uid(user), Action = action,
            ResourceId = resource, SubjectUserId = subject, CreatedUtc = DateTimeOffset.UtcNow });

    private static async Task<IResult> ListPermissions(Guid tenant, TenantAccess access, ClaimsPrincipal user, CancellationToken ct) =>
        await Own(access,user,tenant,ct) ? Results.Ok(TenantPermissions.All()) : Results.NotFound();

    private static async Task<IResult> ListRoles(Guid tenant, AccessControlDbContext db, TenantAccess access, ClaimsPrincipal user, CancellationToken ct)
    {
        if (!await Own(access,user,tenant,ct)) return Results.NotFound();
        return Results.Ok(await db.Roles.AsNoTracking().Where(x => x.TenantId == tenant)
            .Include(x => x.Permissions).OrderBy(x => x.Name).Take(200).ToListAsync(ct));
    }

    public sealed record RoleRequest(string Name, string[] Permissions);
    private static bool Valid(string[]? permissions) => permissions is { Length: > 0 and <= 100 } &&
        permissions.All(TenantPermissions.IsKnown);

    private static async Task<IResult> CreateRole(Guid tenant, RoleRequest input, AccessControlDbContext db,
        TenantAccess access, ClaimsPrincipal user, CancellationToken ct)
    {
        if (!await Own(access,user,tenant,ct)) return Results.NotFound();
        if (string.IsNullOrWhiteSpace(input.Name) || input.Name.Trim().Length > 100 || !Valid(input.Permissions))
            return Results.BadRequest();
        var name = input.Name.Trim();
        var normalized = name.ToUpperInvariant();
        await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, ct);
        if (await db.Roles.AnyAsync(x => x.TenantId == tenant && x.NormalizedName == normalized,ct)) return Results.Conflict();
        var role = new TenantAccessRole { TenantId = tenant, Name = name, NormalizedName = normalized };
        db.Roles.Add(role);
        await db.Permissions.AddRangeAsync(input.Permissions.Distinct(StringComparer.Ordinal).Select(p =>
            new TenantRolePermission { TenantId = tenant, RoleId = role.Id, Permission = p }),ct);
        Log(db,tenant,user,"RoleCreated",role.Id);
        await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
        return Results.Ok(new { role.Id });
    }

    public sealed record PermissionsRequest(string[] Permissions);
    private static async Task<IResult> SetPermissions(Guid tenant, Guid role, PermissionsRequest input, AccessControlDbContext db,
        TenantAccess access, ClaimsPrincipal user, CancellationToken ct)
    {
        if (!await Own(access,user,tenant,ct)) return Results.NotFound();
        if (!Valid(input.Permissions)) return Results.BadRequest();
        await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, ct);
        if (!await db.Roles.AnyAsync(x => x.TenantId == tenant && x.Id == role,ct)) return Results.NotFound();
        await db.Permissions.Where(x => x.TenantId == tenant && x.RoleId == role).ExecuteDeleteAsync(ct);
        await db.Permissions.AddRangeAsync(input.Permissions.Distinct(StringComparer.Ordinal).Select(p =>
            new TenantRolePermission { TenantId = tenant, RoleId = role, Permission = p }),ct);
        Log(db,tenant,user,"PermissionsChanged",role);
        await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
        return Results.NoContent();
    }

    public sealed record AssignRequest(Guid RoleId, long UserId, Guid? CenterId);
    private static async Task<IResult> Assign(Guid tenant, AssignRequest input, AccessControlDbContext db, RadioDbContext radio,
        TenantAccess access, ClaimsPrincipal user, CancellationToken ct)
    {
        if (!await Own(access,user,tenant,ct)) return Results.NotFound();
        if (input.UserId <= 0) return Results.BadRequest();
        var membership = await radio.CompanyUsers.AsNoTracking().Where(x => x.UserId == input.UserId &&
            x.Company.PublicId == tenant && x.Company.IsActive && !x.Company.IsDeleted)
            .Select(x => (Guid?)x.PublicId).SingleOrDefaultAsync(ct);
        if (membership is null) return Results.NotFound();
        if (input.CenterId is Guid center && !await access.Centers(user,tenant,true).AnyAsync(x => x.PublicId == center,ct))
            return Results.NotFound();
        await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
        if (!await db.Roles.AnyAsync(x => x.TenantId == tenant && x.Id == input.RoleId,ct)) return Results.NotFound();
        var existing = await db.Assignments.SingleOrDefaultAsync(x => x.TenantId == tenant && x.RoleId == input.RoleId &&
            x.UserId == input.UserId && x.MembershipId == membership.Value && x.CenterId == input.CenterId,ct);
        if (existing is not null) return Results.Ok(new { existing.Id });
        var row = new TenantRoleAssignment { TenantId = tenant, RoleId = input.RoleId, UserId = input.UserId, MembershipId = membership.Value, CenterId = input.CenterId };
        db.Assignments.Add(row); Log(db,tenant,user,"RoleAssigned",row.Id,input.UserId);
        await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
        return Results.Ok(new { row.Id });
    }

    private static async Task<IResult> ListAssignments(Guid tenant, AccessControlDbContext db, TenantAccess access,
        ClaimsPrincipal user, CancellationToken ct, int page = 1, int size = 25)
    {
        if (!await Own(access,user,tenant,ct)) return Results.NotFound();
        if (page is < 1 or > 100000 || size is < 1 or > 100) return Results.BadRequest();
        return Results.Ok(await db.Assignments.AsNoTracking().Where(x => x.TenantId == tenant)
            .OrderBy(x => x.Id).Skip((page-1)*size).Take(size).ToListAsync(ct));
    }

    private static async Task<IResult> Revoke(Guid tenant, Guid assignment, AccessControlDbContext db, TenantAccess access,
        ClaimsPrincipal user, CancellationToken ct)
    {
        if (!await Own(access,user,tenant,ct)) return Results.NotFound();
        var row = await db.Assignments.SingleOrDefaultAsync(x => x.TenantId == tenant && x.Id == assignment,ct);
        if (row is null) return Results.NotFound();
        db.Assignments.Remove(row); Log(db,tenant,user,"RoleRevoked",row.Id,row.UserId);
        await db.SaveChangesAsync(ct); return Results.NoContent();
    }

    private static async Task<IResult> Audit(Guid tenant, AccessControlDbContext db, TenantAccess access,
        ClaimsPrincipal user, CancellationToken ct, int page = 1, int size = 25)
    {
        if (!await Own(access,user,tenant,ct)) return Results.NotFound();
        if (page is < 1 or > 100000 || size is < 1 or > 100) return Results.BadRequest();
        return Results.Ok(await db.Audit.AsNoTracking().Where(x => x.TenantId == tenant)
            .OrderByDescending(x => x.CreatedUtc).ThenBy(x => x.Id).Skip((page-1)*size).Take(size).ToListAsync(ct));
    }
}
