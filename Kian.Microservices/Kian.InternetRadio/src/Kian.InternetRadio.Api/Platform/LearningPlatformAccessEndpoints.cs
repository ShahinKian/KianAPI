using Kian.InternetRadio.Api.Tenancy;
using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Api.Platform;

// On-behalf-of access decisions: same bearer, same session check and module gate as existing LMS routes.
internal static class LearningPlatformAccessEndpoints
{
    internal static void Map(WebApplication app)
    {
        var group = app.MapGroup("/api/v1/tenants/{tenant:guid}/learning/internal/centers/{center:guid}")
            .RequireAuthorization().RequireRateLimiting("tenant-api");
        group.MapGet("/access", AccessAsync);
        group.MapGet("/content/{content:guid}", ContentAsync);
    }

    private static async Task<IResult> AccessAsync(Guid tenant, Guid center, HttpContext http,
        TenantAccess access, CancellationToken ct)
    {
        http.Response.Headers.CacheControl = "private, no-store";
        if (!await access.Centers(http.User, tenant).AnyAsync(row => row.PublicId == center, ct))
            return Results.NotFound();
        var owner = await access.Centers(http.User, tenant, true).AnyAsync(row => row.PublicId == center, ct);
        return Results.Ok(new { allowed = true, owner, culture = System.Globalization.CultureInfo.CurrentUICulture.Name });
    }

    private static async Task<IResult> ContentAsync(Guid tenant, Guid center, Guid content, string kind,
        HttpContext http, TenantAccess access, LibraryDbContext library, CancellationToken ct)
    {
        http.Response.Headers.CacheControl = "private, no-store";
        if (kind is not ("Audio" or "Video") ||
            !await access.Centers(http.User, tenant, true).AnyAsync(row => row.PublicId == center, ct))
            return Results.NotFound();
        return await library.Contents.AnyAsync(row => row.TenantId == tenant && row.Id == content && row.MediaKind == kind, ct)
            ? Results.NoContent() : Results.NotFound();
    }
}
