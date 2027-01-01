#nullable enable
using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Api.Platform;

// Bounded archive of completed diagnostic generations, not an uninterrupted recording.
internal static class LiveRecordingArchive
{
    internal static async Task<bool> RegisterAsync(StreamingDbContext db,string root,Guid tenant,Guid channel,Guid publisher,Guid generation,
        long tenantLimit,CancellationToken ct)
    {
        if(tenantLimit is <8388608 or >1099511627776)return false;
        var path=LiveRenditionSnapshot.DirectoryFor(root,tenant,channel,publisher,generation);
        if(path is null || !LiveRenditionSnapshot.SafeDirectory(path))return false;
        var files=new DirectoryInfo(path).EnumerateFileSystemInfos().Take(41).ToArray();
        if(files.Length is <1 or >40 || files.Any(x=>x is not FileInfo || x.Attributes.HasFlag(FileAttributes.ReparsePoint) || !LiveRenditionSnapshot.ValidResource(x.Name)))return false;
        var bytes=files.Cast<FileInfo>().Sum(x=>x.Length);
        if(bytes is <=0 or >8388608 || !files.Any(x=>string.Equals(x.Name, "master.m3u8", StringComparison.Ordinal)))return false;
        await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
        // Tenant-wide lock serializes archive admission across channels and replicas.
        if(!await LiveAudienceQuota.LockAsync(db,tenant,ct))return false;
        var now=DateTimeOffset.UtcNow;
        var policy=await db.LiveChannelRows.AsNoTracking().SingleOrDefaultAsync(x=>x.TenantId==tenant && x.Id==channel && x.Enabled && x.RecordingEnabled,ct);
        var lease=await db.LiveTranscodingLeases.AsNoTracking().SingleOrDefaultAsync(x=>x.Id==generation && x.TenantId==tenant &&
            x.ChannelId==channel && x.PublisherLeaseId==publisher && x.EndReason=="Completed" && x.EndedUtc!=null && x.EndedUtc>=now.AddSeconds(-20),ct);
        if(policy is null || lease is null || lease.EndedUtc<=lease.StartedUtc)return false;
        if(await db.LiveRecordingRows.AnyAsync(x=>x.GenerationId==generation,ct))return false;
        var used=await db.LiveRecordingRows.Where(x=>x.TenantId==tenant && x.Status!="Deleted").SumAsync(x=>(long?)x.SizeBytes,ct)??0;
        if(used<0 || used>tenantLimit || bytes>tenantLimit-used)return false;
        // The archive stores the capture interval as observed by the worker, not a frame-accurate timestamp.
        var row=new LiveRecording{TenantId=tenant,ChannelId=channel,PublisherLeaseId=publisher,GenerationId=generation,
            StartedUtc=lease.StartedUtc,EndedUtc=lease.EndedUtc,RetainUntilUtc=lease.EndedUtc!.Value.AddSeconds(Math.Clamp(policy.DvrSeconds,60,86400)),
            SizeBytes=bytes,Status="Archived",StorageKey=generation.ToString("N")};
        db.LiveRecordingRows.Add(row);await db.SaveChangesAsync(ct);await tx.CommitAsync(ct);return true;
    }

    internal static async Task SweepAsync(StreamingDbContext db,string root,DateTimeOffset now,CancellationToken ct)
    {
        var rows=await db.LiveRecordingRows.AsNoTracking().Where(x=>x.GenerationId!=null && x.TenantId!=null && x.PublisherLeaseId!=null &&
            x.RetainUntilUtc<=now && x.Status=="Archived" && (x.CleanupRetryUtc==null || x.CleanupRetryUtc<=now)).OrderBy(x=>x.RetainUntilUtc).ThenBy(x=>x.Id).Take(64).ToListAsync(ct);
        foreach(var row in rows)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                if(!LiveRenditionSnapshot.DeleteGeneration(root,row.TenantId!.Value,row.ChannelId,row.PublisherLeaseId!.Value,row.GenerationId!.Value))throw new IOException("Archive cleanup refused.");
                await db.LiveRecordingRows.Where(x=>x.Id==row.Id && x.Status=="Archived" && x.RetainUntilUtc<=now)
                    .ExecuteUpdateAsync(s=>s.SetProperty(x=>x.Status,"Deleted").SetProperty(x=>x.CleanupRetryUtc,(DateTimeOffset?)null),ct);
                LivePlatformMetrics.Cleanup("archive","deleted");
            }
            catch(Exception ex) when(ex is IOException or UnauthorizedAccessException)
            {
                await db.LiveRecordingRows.Where(x=>x.Id==row.Id && x.Status=="Archived")
                    .ExecuteUpdateAsync(s=>s.SetProperty(x=>x.CleanupRetryUtc,(DateTimeOffset?)now.AddMinutes(5)),ct);
                LivePlatformMetrics.Cleanup("archive","retry");
            }
        }
    }
}
