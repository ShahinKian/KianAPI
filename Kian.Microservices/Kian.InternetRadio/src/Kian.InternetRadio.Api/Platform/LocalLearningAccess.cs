using System.Globalization;
using System.Security.Claims;
using Kian.InternetRadio.Api.Tenancy;
using Kian.InternetRadio.DataAccess.Platform;
using Kian.InternetRadio.DataAccess.Context;
using Kian.Learning.Business;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Api.Platform;

// Compatibility adapter for existing combined deployments. LMS business code has no Radio dependency.
internal sealed class LocalLearningAccess(TenantAccess access, LibraryDbContext library, RadioDbContext radio) : ILearningAccess
{
    public string Culture => CultureInfo.CurrentUICulture.Name;

    public Task<bool> CanAccessTenantAsync(ClaimsPrincipal user, Guid tenant, CancellationToken cancellationToken) =>
        access.Companies(user).AnyAsync(row => row.PublicId == tenant, cancellationToken);

    public Task<bool> CanManageTenantAsync(ClaimsPrincipal user, Guid tenant, CancellationToken cancellationToken) =>
        access.Companies(user, true).AnyAsync(row => row.PublicId == tenant, cancellationToken);

    public Task<bool> IsTenantMemberAsync(ClaimsPrincipal user, Guid tenant, long actor, CancellationToken cancellationToken) =>
        radio.CompanyUsers.AnyAsync(row => row.UserId == actor && row.Company.PublicId == tenant &&
            row.Company.IsActive && !row.Company.IsDeleted, cancellationToken);

    public Task<bool> CanAccessCenterAsync(ClaimsPrincipal user, Guid tenant, Guid center, bool requireOwner, CancellationToken cancellationToken) =>
        access.Centers(user, tenant, requireOwner).AnyAsync(row => row.PublicId == center, cancellationToken);

    public Task<bool> CanRecordMediaProgressAsync(HttpContext http, Guid tenant, Guid center, Guid content, CancellationToken cancellationToken) =>
        PlaybackAccess.CanRecordLearningProgressAsync(library, tenant, center, content, AudienceEntitlement.Actor(http.User),
            PlaybackAccess.Region(http, http.RequestServices.GetRequiredService<IConfiguration>()), cancellationToken);

    public Task<bool> ContentMatchesAsync(ClaimsPrincipal user, Guid tenant, Guid center, Guid content, string kind, CancellationToken cancellationToken) =>
        library.Contents.AnyAsync(row => row.TenantId == tenant && row.Id == content && row.MediaKind == kind, cancellationToken);
}
