#nullable enable
using Kian.InternetRadio.DataAccess.Platform;
using Kian.InternetRadio.Api.Platform.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Api.Platform;

public static class PlaybackAccess
{
    public static Task<bool> IsPublishedAsync(LibraryDbContext db, Guid tenant, Guid center,
        Guid content, DateTimeOffset now, CancellationToken ct, string? trustedCountry=null) =>
        db.Contents.AnyAsync(x => x.TenantId == tenant && x.Id == content && !x.ClassroomPrivate && x.Status == "Published" &&
            (!db.RegionalRights.Any(g=>g.TenantId==tenant && g.ContentId==content) ||
                (trustedCountry!=null && db.RegionalRights.Any(g=>g.TenantId==tenant && g.ContentId==content && g.Country==trustedCountry))) &&
            db.Publications.Any(p => p.TenantId == tenant && p.CenterId == center && p.ContentId == content &&
                p.Enabled && p.StartUtc <= now && (p.EndUtc == null || p.EndUtc > now)) &&
            db.Rights.Any(r => r.TenantId == tenant && r.ContentId == content && r.AllowOnDemand &&
                r.ValidFromUtc <= now && (r.ValidUntilUtc == null || r.ValidUntilUtc > now)), ct);
    internal static Task<bool> EntitledAsync(LibraryDbContext db,Guid tenant,Guid content,long user,DateTimeOffset now,CancellationToken ct)=>
        db.Contents.AnyAsync(x=>x.TenantId==tenant && x.Id==content && !x.ClassroomPrivate && user>0 &&
            (!db.ContentAccessPolicies.Any(p=>p.TenantId==tenant && p.ContentId==content && p.Mode!="Free") ||
             db.ContentAccessGrants.Any(g=>g.TenantId==tenant && g.ContentId==content && g.UserId==user &&
                 g.StartsUtc<=now && g.EndsUtc>now) ||
             db.AudiencePackageContents.Any(link=>link.TenantId==tenant && link.ContentId==content &&
                 db.AudiencePackages.Any(p=>p.TenantId==tenant && p.Id==link.PackageId && p.Enabled) &&
                 db.AudiencePackageMemberships.Any(m=>m.TenantId==tenant && m.PackageId==link.PackageId && m.UserId==user &&
                     !m.Revoked && m.StartsUtc<=now && m.EndsUtc>now))),ct);
    internal static string? Region(HttpContext http,IConfiguration config)=>
        TrustedRegionMiddleware.PlaybackCountry(http,config);

    internal static async Task<bool> CanRecordLearningProgressAsync(LibraryDbContext library, Guid tenant, Guid center,
        Guid content, long actor, string? country, CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        return actor > 0 && await IsPublishedAsync(library,tenant,center,content,now,ct,country) &&
            await EntitledAsync(library,tenant,content,actor,now,ct);
    }

    internal static async Task<bool> HlsAuthorizedAsync(LibraryDbContext db,PlaybackSession session,HttpContext http,
        IConfiguration config,DateTimeOffset now,CancellationToken ct)
    {
        if(session.DrmPackageId is not null)return false;
        if((session.LearningCourseId is not null || session.LearningLessonId is not null) && (!config.GetValue<bool>("Storage:HlsSegmentProxyEnabled") || !await LearningPlaybackAccess.AllowedAsync(http,session.TenantId,session.CenterId,session.ContentId,session.UserId,session.LearningCourseId,session.LearningLessonId,now,ct)))return false;
        var country=Region(http,config);
        if(session.RegionalCountry is not null && !string.Equals(session.RegionalCountry,country,StringComparison.Ordinal))return false;
        return await IsPublishedAsync(db,session.TenantId,session.CenterId,session.ContentId,now,ct,session.RegionalCountry) &&
            await EntitledAsync(db,session.TenantId,session.ContentId,session.UserId,now,ct);
    }
}
