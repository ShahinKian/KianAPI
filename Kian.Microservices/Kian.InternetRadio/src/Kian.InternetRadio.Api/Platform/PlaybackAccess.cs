using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Api.Platform;

public static class PlaybackAccess
{
    public static Task<bool> IsPublishedAsync(LibraryDbContext db, Guid tenant, Guid center,
        Guid content, DateTimeOffset now, CancellationToken ct) =>
        db.Contents.AnyAsync(x => x.TenantId == tenant && x.Id == content && x.Status == "Published" &&
            !db.RegionalRights.Any(g=>g.TenantId==tenant && g.ContentId==content) &&
            db.Publications.Any(p => p.TenantId == tenant && p.CenterId == center && p.ContentId == content &&
                p.Enabled && p.StartUtc <= now && (p.EndUtc == null || p.EndUtc > now)) &&
            db.Rights.Any(r => r.TenantId == tenant && r.ContentId == content && r.AllowOnDemand &&
                r.ValidFromUtc <= now && (r.ValidUntilUtc == null || r.ValidUntilUtc > now)), ct);
}
