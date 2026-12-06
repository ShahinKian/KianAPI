#nullable enable
using Kian.InternetRadio.Api.Platform.Infrastructure;
using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Api.Platform;

internal static class LiveAudienceQuota
{
    // Deliberately separate quota pool from VOD; cross-database combined admission is not atomic.
    internal static async Task<IResult?> CheckAsync(StreamingDbContext db,HttpContext http,Guid tenant,DateTimeOffset now,bool newSession,CancellationToken ct)
    {
        var config=http.RequestServices.GetRequiredService<IConfiguration>();
        if(!config.GetValue<bool>("LiveStreaming:AudienceQuota:Enforce"))return null;
        var limit=await PlaybackAdmission.TenantLimitAsync(http.RequestServices,tenant,now,ct);
        if(limit is null)return Results.StatusCode(403);
        var count=await db.LiveAudienceSessions.CountAsync(x=>x.TenantId==tenant && x.EndedUtc==null && x.ExpiresUtc>now,ct);
        if(newSession?count>=limit.Value:count>limit.Value)return Results.Conflict("Tenant live audience capacity reached.");
        return null;
    }
}
