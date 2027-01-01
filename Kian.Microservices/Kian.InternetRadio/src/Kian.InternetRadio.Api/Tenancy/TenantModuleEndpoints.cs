#nullable enable
using Kian.InternetRadio.DataAccess.Context;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Api.Tenancy;

internal static class TenantModuleEndpoints
{
    internal static void Map(RouteGroupBuilder group)
    {
        var modules = group.MapGroup("/{tenant:guid}/module-access").RequireAuthorization("PlatformAdmin");
        modules.MapGet("/", Read);
        modules.MapPut("/", Save);
    }

    private static async Task<IResult> Read(Guid tenant, RadioDbContext db, HttpContext http, CancellationToken ct)
    {
        http.Response.Headers.CacheControl = "private, no-store";
        var row = await db.Companies.IgnoreQueryFilters().AsNoTracking()
            .Where(x => x.PublicId == tenant && !x.IsDeleted)
            .Select(x => new { x.Name, x.ModuleMask }).SingleOrDefaultAsync(ct);
        return row is null ? Results.NotFound() : Results.Ok(new
        {
            tenantName = row.Name,
            modules = TenantModulePolicy.Selected(row.ModuleMask),
            configured = row.ModuleMask.HasValue
        });
    }

    public sealed record ModuleRequest(string[] Modules);

    private static async Task<IResult> Save(Guid tenant, ModuleRequest request, RadioDbContext db,
        ILogger<TenantMembershipService> logger, CancellationToken ct)
    {
        if (!TenantModulePolicy.TryMask(request.Modules, out var mask)) return Results.BadRequest();
        var row = await db.Companies.IgnoreQueryFilters()
            .SingleOrDefaultAsync(x => x.PublicId == tenant && !x.IsDeleted, ct);
        if (row is null) return Results.NotFound();
        row.ModuleMask = mask;
        await db.SaveChangesAsync(ct);
        logger.LogInformation("Tenant module access changed: {TenantId}, mask {ModuleMask}", tenant, mask);
        return Results.NoContent();
    }
}
