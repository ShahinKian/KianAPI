using System.Security.Cryptography;
using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Api.Platform.Infrastructure;

public static class PlaybackWatermark
{
    public static void Assign(PlaybackSession session,PlaybackWatermarkPolicy? policy)
    {
        if(!string.Equals(session.MediaKind, "Video", StringComparison.Ordinal) || policy?.Enabled!=true) return;
        session.WatermarkCode=Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
        session.WatermarkPolicyRevision=policy.Revision;
        session.WatermarkOpacityPercent=policy.OpacityPercent;
        session.WatermarkMoveIntervalSeconds=policy.MoveIntervalSeconds;
    }
    public static object? Describe(PlaybackSession session)=>session.WatermarkCode is null?null:new
    {
        mode="PlayerOverlay", code=session.WatermarkCode, opacityPercent=session.WatermarkOpacityPercent,
        moveIntervalSeconds=session.WatermarkMoveIntervalSeconds, policyRevision=session.WatermarkPolicyRevision,
        positions=new[]{"TopLeft","BottomRight","TopRight","BottomLeft"}
    };
    public static async Task<bool> IsCurrentAsync(LibraryDbContext db,PlaybackSession session,CancellationToken ct)
    {
        if(!string.Equals(session.MediaKind, "Video", StringComparison.Ordinal)) return true;
        var policy=await db.PlaybackWatermarkPolicies.AsNoTracking().SingleOrDefaultAsync(x=>x.TenantId==session.TenantId,ct);
        return policy?.Enabled!=true || (session.WatermarkCode is not null && session.WatermarkPolicyRevision==policy.Revision);
    }
}
