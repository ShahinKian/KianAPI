#nullable enable
using System.Security.Claims;
using Kian.InternetRadio.Api.Tenancy;
using Kian.InternetRadio.DataAccess.Platform;
using Kian.Learning.Business;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Api.Platform;

// Media/provider-specific integrations remain in their existing host.
internal static class ClassroomInteractiveEndpoints
{
    internal static void Map(RouteGroupBuilder g)
    {
        var room=g.MapGroup("/courses/{course:guid}/sessions/{session:guid}/interactive");
        ClassroomRuntimeEndpoints.Map(room);
        ClassroomPresenceEndpoints.Map(room);
        ClassroomRecordingEndpoints.Map(room);
        ClassroomArchiveEndpoints.Map(room);
        ClassroomCaptureEndpoints.Map(room);
    }

    internal static Task<LearningInteractiveEndpoints.Grant?> Allowed(Guid tenant,Guid course,Guid session,
        LearningDbContext db,TenantAccess access,ClaimsPrincipal user,DateTimeOffset now,CancellationToken ct) =>
        LearningInteractiveEndpoints.AllowedAsync(tenant,course,session,db,
            (principal,tenantId,center,owner,token)=>access.Centers(principal,tenantId,owner).AnyAsync(row=>row.PublicId==center,token),
            user,now,ct);
}
