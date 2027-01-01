#nullable enable
using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Api.Platform.Infrastructure;

internal static class PlaybackQualityRetention
{
    // Do not remove deduplication records from renewable sessions.
    internal static async Task<int> PurgeBatchAsync(LibraryDbContext db,DateTimeOffset now,int days,int batchSize,CancellationToken ct)
    {
        if(days is <7 or >365)throw new ArgumentOutOfRangeException(nameof(days), "Retention must be between 7 and 365 days.");
        if(batchSize is <1 or >2000)throw new ArgumentOutOfRangeException(nameof(batchSize), "Batch size must be between 1 and 2000.");
        var cutoff=now.AddDays(-days);
        return await db.PlaybackQualityEvents.Where(e=>e.ReceivedUtc<cutoff &&
            db.PlaybackSessions.Any(s=>s.TenantId==e.TenantId && s.Id==e.SessionId &&
                (s.EndedUtc!=null || s.ExpiresUtc<=now)))
            .OrderBy(e=>e.ReceivedUtc).ThenBy(e=>e.TenantId).ThenBy(e=>e.SessionId).ThenBy(e=>e.EventId)
            .Take(batchSize).ExecuteDeleteAsync(ct);
    }
}
