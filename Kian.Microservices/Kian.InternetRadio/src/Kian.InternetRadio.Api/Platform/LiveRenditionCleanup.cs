#nullable enable
using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Api.Platform;

// Durable progress across restarts. Multiple workers may race to delete the same immutable
// expired generation; deletion is idempotent and failures are retried.
internal static class LiveRenditionCleanup
{
    internal static async Task<int> SweepAsync(StreamingDbContext db,string root,DateTimeOffset now,CancellationToken ct)
    {
        if(!Path.IsPathFullyQualified(root) || !LiveRenditionSnapshot.SafeDirectory(root))return 0;
        var cutoff=now.AddMinutes(-2);
        // Reclaim abandoned leases even when no new publisher is available for admission.
        await db.LiveTranscodingLeases.Where(x=>x.EndedUtc==null && x.ExpiresUtc<=now)
            .ExecuteUpdateAsync(s=>s.SetProperty(x=>x.EndedUtc,(DateTimeOffset?)now).SetProperty(x=>x.EndReason,"Expired"),ct);
        var batch=await db.LiveTranscodingLeases.AsNoTracking().Where(x=>x.EndedUtc<cutoff &&
            x.SnapshotCleanedUtc==null && (x.SnapshotCleanupRetryUtc==null || x.SnapshotCleanupRetryUtc<=now))
            .OrderBy(x=>x.EndedUtc).ThenBy(x=>x.Id)
            .Select(x=>new{x.Id,x.TenantId,x.ChannelId,x.PublisherLeaseId}).Take(64).ToListAsync(ct);
        var cleaned=0;
        foreach(var item in batch)
        {
            ct.ThrowIfCancellationRequested();
            bool deleted;
            try{deleted=LiveRenditionSnapshot.DeleteGeneration(root,item.TenantId,item.ChannelId,item.PublisherLeaseId,item.Id);}
            catch(Exception ex) when(ex is IOException or UnauthorizedAccessException){deleted=false;}
            var rows=db.LiveTranscodingLeases.Where(x=>x.Id==item.Id && x.TenantId==item.TenantId &&
                x.EndedUtc<cutoff && x.SnapshotCleanedUtc==null);
            LivePlatformMetrics.Cleanup("snapshot",deleted?"deleted":"retry");
            if(deleted)
                cleaned+=await rows.ExecuteUpdateAsync(s=>s.SetProperty(x=>x.SnapshotCleanedUtc,(DateTimeOffset?)now)
                    .SetProperty(x=>x.SnapshotCleanupRetryUtc,(DateTimeOffset?)null),ct);
            else
                await rows.ExecuteUpdateAsync(s=>s.SetProperty(x=>x.SnapshotCleanupRetryUtc,(DateTimeOffset?)now.AddMinutes(5)),ct);
        }
        return cleaned;
    }
}
