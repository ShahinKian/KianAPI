#nullable enable
using Kian.InternetRadio.Api.Platform.Infrastructure;
using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Api.Platform;

internal static class PlatformStatusEndpoints
{
    internal static void Map(WebApplication app) => app.MapGet("/api/v1/tenants/platform/modules", Read)
        .RequireAuthorization("PlatformAdmin").RequireRateLimiting("tenant-api");

    internal sealed record ModuleStatus(string Key, string Database, bool DependencyConfigured);

    private static async Task<IResult> Read(HttpContext http, CancellationToken ct)
    {
        http.Response.Headers.CacheControl = "private, no-store";
        var services = http.RequestServices;
        var library = services.GetService<LibraryDbContext>();
        var storage = services.GetService<IPrivateMediaStore>() is not null;
        var rows = await Task.WhenAll(
            Check("accessControl", services.GetService<AccessControlDbContext>(), true, ct),
            Check("advertising", services.GetService<AdvertisingDbContext>(), true, ct),
            Check("commercial", services.GetService<CommercialDbContext>(), true, ct),
            Check("learning", services.GetService<LearningDbContext>(), library is not null, ct),
            Check("library", library, true, ct),
            Check("media", services.GetService<MediaAssetDbContext>(), library is not null && storage, ct),
            Check("notifications", services.GetService<NotificationDbContext>(), true, ct),
            Check("portal", services.GetService<PortalDbContext>(), true, ct),
            Check("streaming", services.GetService<StreamingDbContext>(), true, ct),
            Check("tenantProfile", services.GetService<TenantProfileDbContext>(), true, ct));
        return Results.Ok(new { modules = rows, privateStorageConfigured = storage, tenantModuleAccessSupported = true });
    }

    private static async Task<ModuleStatus> Check(string key, DbContext? db, bool dependencyConfigured, CancellationToken ct)
    {
        if (db is null) return new ModuleStatus(key, "notConfigured", dependencyConfigured);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(4));
        try
        {
            var connected = await db.Database.CanConnectAsync(timeout.Token);
            return new ModuleStatus(key, connected ? "connected" : "unreachable", dependencyConfigured);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return new ModuleStatus(key, "unreachable", dependencyConfigured);
        }
    }
}
