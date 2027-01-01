using System.Security.Claims;
using Microsoft.AspNetCore.Http;

namespace Kian.Learning.Business;

/// <summary>Current caller's access decisions, owned by Platform/Media, not LMS.</summary>
public interface ILearningAccess
{
    string Culture { get; }
    Task<bool> CanAccessTenantAsync(ClaimsPrincipal user, Guid tenant, CancellationToken cancellationToken);
    Task<bool> CanManageTenantAsync(ClaimsPrincipal user, Guid tenant, CancellationToken cancellationToken);
    Task<bool> IsTenantMemberAsync(ClaimsPrincipal user, Guid tenant, long actor, CancellationToken cancellationToken);
    Task<bool> CanAccessCenterAsync(ClaimsPrincipal user, Guid tenant, Guid center, bool requireOwner, CancellationToken cancellationToken);
    Task<bool> CanRecordMediaProgressAsync(HttpContext http, Guid tenant, Guid center, Guid content, CancellationToken cancellationToken);
    Task<bool> ContentMatchesAsync(ClaimsPrincipal user, Guid tenant, Guid center, Guid content, string kind, CancellationToken cancellationToken);
}

internal static class LearningActor
{
    internal static long Id(ClaimsPrincipal user) =>
        long.TryParse(user.FindFirst(ClaimTypes.NameIdentifier)?.Value, System.Globalization.CultureInfo.InvariantCulture, out var id) ? id : 0;
}
