using System.Security.Claims;
using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Api.Tenancy;

public static class TenantPermissions
{
    public const string ContentRightsManage = "content.rights.manage";
    public const string ContentEdit = "content.edit";
    public const string ContentMetadata = "content.metadata";
    public const string ContentReview = "content.review";
    public const string ContentCreate = "content.create";
    public const string ContentPublish = "content.publish";
    public const string MediaUpload = "media.upload";
    public const string BroadcastEdit = "broadcast.edit";
    public const string BroadcastApprove = "broadcast.approve";
    public const string BroadcastPublish = "broadcast.publish";

    private static readonly HashSet<string> Catalog = new(StringComparer.Ordinal)
    {
        ContentRightsManage, ContentEdit, ContentMetadata, ContentReview, ContentCreate, ContentPublish, MediaUpload, BroadcastEdit, BroadcastApprove, BroadcastPublish
    };

    public static bool IsKnown(string? permission) => permission is not null && Catalog.Contains(permission);
    public static string[] All() => Catalog.OrderBy(x => x, StringComparer.Ordinal).ToArray();
}

public sealed class TenantPermissionService(TenantAccess access, Kian.InternetRadio.DataAccess.Context.RadioDbContext radio, IServiceProvider services)
{
    public async Task<bool> AllowsAsync(ClaimsPrincipal user, Guid tenant, string permission,
        Guid? center, CancellationToken ct)
    {
        if (!TenantPermissions.IsKnown(permission) ||
            !long.TryParse(user.FindFirst(ClaimTypes.NameIdentifier)?.Value, System.Globalization.CultureInfo.InvariantCulture, out var uid) || uid <= 0 ||
            !await access.Companies(user).AnyAsync(x => x.PublicId == tenant, ct)) return false;
        if (center is Guid centerId && !await access.Centers(user, tenant).AnyAsync(x => x.PublicId == centerId, ct))
            return false;
        if (await access.Companies(user, true).AnyAsync(x => x.PublicId == tenant, ct)) return true;
        var db = services.GetService<AccessControlDbContext>();
        if (db is null) return false;
        var membership = await radio.CompanyUsers.AsNoTracking().Where(x => x.UserId == uid && x.Company.PublicId == tenant)
            .Select(x => (Guid?)x.PublicId).SingleOrDefaultAsync(ct);
        if (membership is null) return false;
        return await db.Assignments.AnyAsync(a => a.TenantId == tenant && a.UserId == uid && a.MembershipId == membership &&
            (a.CenterId == null || (center != null && a.CenterId == center)) &&
            db.Permissions.Any(p => p.TenantId == tenant && p.RoleId == a.RoleId && p.Permission == permission), ct);
    }
}
