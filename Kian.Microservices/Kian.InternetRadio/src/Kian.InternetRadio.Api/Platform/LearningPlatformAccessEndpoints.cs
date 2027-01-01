#nullable enable
using Kian.Core.Globalization;
using Kian.InternetRadio.Api.Platform.Infrastructure;
using Kian.InternetRadio.Api.Tenancy;
using Kian.InternetRadio.DataAccess.Platform;
using Kian.InternetRadio.DataAccess.Context;
using Kian.Learning.Business;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Api.Platform;

// On-behalf-of access decisions: same bearer, same session check and module gate as existing LMS routes.
internal static class LearningPlatformAccessEndpoints
{
    internal static void Map(WebApplication app)
    {
        var group = app.MapGroup("/api/v1/tenants/{tenant:guid}/learning/internal")
            .RequireAuthorization().RequireRateLimiting("tenant-api");
        group.AddEndpointFilter(async (context, next) =>
        {
            var http = context.HttpContext;
            http.Response.Headers.CacheControl = "private, no-store";
            var configuration = http.RequestServices.GetRequiredService<IConfiguration>();
            var supplied = http.Request.Headers[LearningInternalCredential.Header];
            if (supplied.Count != 1 || !LearningInternalCredential.Matches(
                configuration[LearningInternalCredential.ConfigurationKey], supplied.ToString()))
                return Results.NotFound();
            return await next(context);
        });
        group.MapGet("/access", TenantAsync);
        group.MapGet("/manage", ManageAsync);
        group.MapGet("/members/{actor:long}", MemberAsync);
        var centers = group.MapGroup("/centers/{center:guid}");
        centers.MapGet("/access", AccessAsync);
        centers.MapGet("/content/{content:guid}", ContentAsync);
        centers.MapGet("/content/{content:guid}/progress-access", ProgressAccessAsync);
    }

    private static async Task<IResult> TenantAsync(Guid tenant, HttpContext http, TenantAccess access, CancellationToken ct) =>
        await access.Companies(http.User).AnyAsync(row => row.PublicId == tenant, ct)
            ? Results.NoContent() : Results.NotFound();

    private static async Task<IResult> ManageAsync(Guid tenant, HttpContext http, TenantAccess access, CancellationToken ct) =>
        await access.Companies(http.User, true).AnyAsync(row => row.PublicId == tenant, ct)
            ? Results.NoContent() : Results.NotFound();

    // The service credential is mandatory as this decision must not be a public member-enumeration API.
    private static async Task<IResult> MemberAsync(Guid tenant, long actor, HttpContext http,
        TenantAccess access, RadioDbContext radio, CancellationToken ct)
    {
        if (actor <= 0 || !await access.Companies(http.User).AnyAsync(row => row.PublicId == tenant, ct))
            return Results.NotFound();
        return await radio.CompanyUsers.AnyAsync(row => row.UserId == actor &&
            row.Company.PublicId == tenant && row.Company.IsActive && !row.Company.IsDeleted, ct)
            ? Results.NoContent() : Results.NotFound();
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

    // This internal route accepts only the LMS service's verified region, never a raw edge/client header.
    private static async Task<IResult> ProgressAccessAsync(Guid tenant, Guid center, Guid content, HttpContext http,
        TenantAccess access, LibraryDbContext library, IConfiguration configuration, CancellationToken ct)
    {
        var supplied = http.Request.Headers[LearningInternalCredential.VerifiedCountryHeader];
        string? country = null;
        if (supplied.Count != 0)
        {
            if (supplied.Count != 1 || !TrustedRegion.IsTrustedCountry(supplied[0]) ||
                !TrustedRegionMiddleware.PlaybackRegionEnabled(configuration))
                return Results.NotFound();
            country = supplied[0];
        }
        if (!await access.Centers(http.User, tenant).AnyAsync(row => row.PublicId == center, ct))
            return Results.NotFound();
        return await PlaybackAccess.CanRecordLearningProgressAsync(library, tenant, center, content,
            AudienceEntitlement.Actor(http.User), country, ct) ? Results.NoContent() : Results.NotFound();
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
