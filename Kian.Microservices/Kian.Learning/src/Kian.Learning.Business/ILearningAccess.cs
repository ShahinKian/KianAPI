using System.Security.Claims;

namespace Kian.Learning.Business;

/// <summary>Current caller's access decisions, owned by Platform/Media, not LMS.</summary>
public interface ILearningAccess
{
    string Culture { get; }
    Task<bool> CanAccessCenterAsync(ClaimsPrincipal user, Guid tenant, Guid center, bool requireOwner, CancellationToken cancellationToken);
    Task<bool> ContentMatchesAsync(ClaimsPrincipal user, Guid tenant, Guid center, Guid content, string kind, CancellationToken cancellationToken);
}

internal static class LearningActor
{
    internal static long Id(ClaimsPrincipal user) =>
        long.TryParse(user.FindFirst(ClaimTypes.NameIdentifier)?.Value, System.Globalization.CultureInfo.InvariantCulture, out var id) ? id : 0;
}
