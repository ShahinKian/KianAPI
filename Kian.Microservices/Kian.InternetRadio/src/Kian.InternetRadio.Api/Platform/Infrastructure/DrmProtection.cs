using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Api.Platform.Infrastructure;

public static class DrmProtection
{
    // Until a verified package delivery and license adapter exist, mandatory DRM must never fall back to clear/HLS AES.
    public static Task<bool> IsRequiredAsync(LibraryDbContext db,Guid tenant,CancellationToken ct)=>
        db.DrmProtectionPolicies.AnyAsync(x=>x.TenantId==tenant && x.Required,ct);
    public static bool ValidCode(string? code)=>code is {Length:>0 and <=40} &&
        code.All(c=>char.IsAsciiLetterOrDigit(c) || c=='-');
}
