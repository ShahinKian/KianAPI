using System.Globalization;
using System.Security.Claims;
using Kian.InternetRadio.Api.Tenancy;
using Kian.InternetRadio.DataAccess.Platform;
using Kian.Learning.Business;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Api.Platform;

// Compatibility adapter for existing combined deployments. LMS business code has no Radio dependency.
internal sealed class LocalLearningAccess(TenantAccess access, LibraryDbContext library) : ILearningAccess
{
    public string Culture => CultureInfo.CurrentUICulture.Name;

    public Task<bool> CanAccessCenterAsync(ClaimsPrincipal user, Guid tenant, Guid center, bool requireOwner, CancellationToken cancellationToken) =>
        access.Centers(user, tenant, requireOwner).AnyAsync(row => row.PublicId == center, cancellationToken);

    public Task<bool> ContentMatchesAsync(ClaimsPrincipal user, Guid tenant, Guid center, Guid content, string kind, CancellationToken cancellationToken) =>
        library.Contents.AnyAsync(row => row.TenantId == tenant && row.Id == content && row.MediaKind == kind, cancellationToken);
}
