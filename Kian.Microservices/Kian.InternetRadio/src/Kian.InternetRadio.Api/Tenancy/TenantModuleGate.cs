#nullable enable
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Api.Tenancy;

// Global administrators retain operational access. Tenant identities must pass both the
// module entitlement and the endpoint's existing role/membership/resource checks.
public sealed class TenantModuleGate(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext http, TenantAccess access)
    {
        var template = (http.GetEndpoint() as RouteEndpoint)?.RoutePattern.RawText;
        var module = TenantModulePolicy.RequiredModule(template);
        if (module is null || http.User.Identity?.IsAuthenticated != true || http.User.IsInRole("Admin"))
        {
            await next(http);
            return;
        }

        if (!Guid.TryParse(http.Request.RouteValues["tenant"]?.ToString(), out var tenant))
        {
            http.Response.StatusCode = StatusCodes.Status404NotFound;
            return;
        }

        var row = await access.Companies(http.User).Where(x => x.PublicId == tenant)
            .Select(x => new { x.ModuleMask }).SingleOrDefaultAsync(http.RequestAborted);
        if (row is null || !TenantModulePolicy.IsEnabled(row.ModuleMask, module))
        {
            http.Response.StatusCode = StatusCodes.Status404NotFound;
            return;
        }

        await next(http);
    }
}
