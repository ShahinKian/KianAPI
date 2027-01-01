using System.Security.Claims;
using Kian.InternetRadio.Api.Tenancy;
using Kian.InternetRadio.DataAccess.Platform;
using Kian.Learning.Business;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Api.Platform;

// Compatibility for classroom flows while they still run on Radio.
internal static class LearningPaths
{
    internal static Task<bool> Reviewer(Guid tenant, Guid course, LearningDbContext db,
        TenantAccess access, ClaimsPrincipal user, bool verify, CancellationToken ct) =>
        LearningPathEndpoints.ReviewerAsync(tenant, course, db,
            (principal, tenantId, center, owner, token) =>
                access.Centers(principal, tenantId, owner).AnyAsync(row => row.PublicId == center, token),
            user, verify, ct);
}
