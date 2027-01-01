using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Api.Platform.Infrastructure;

public sealed class DrmCleanupProcessor(LibraryDbContext db,IDrmLicenseProvider provider,IConfiguration config)
{
    public async Task RunAsync(Guid tenant,Guid job,CancellationToken ct)
    {
        if(!config.GetValue<bool>("MediaProtection:Drm:CleanupEnabled")) return;
        var now=DateTimeOffset.UtcNow; var lease=Guid.NewGuid();
        var claimed=await db.DrmPackagingJobs.Where(x=>x.TenantId==tenant && x.Id==job &&
            x.PackageId==null && (x.Status=="Failed" || x.Status=="Cancelled") &&
            (x.FailureCode==null || x.FailureCode!="DuplicatePackage") && x.CleanupStatus=="Pending" &&
            x.CleanupNextUtc<=now && (x.LeaseUntilUtc==null || x.LeaseUntilUtc<=now))
            .ExecuteUpdateAsync(s=>s.SetProperty(x=>x.LeaseId,(Guid?)lease)
                .SetProperty(x=>x.LeaseUntilUtc,(DateTimeOffset?)now.AddSeconds(60)),ct);
        if(claimed!=1) return;
        var row=await db.DrmPackagingJobs.SingleOrDefaultAsync(x=>x.TenantId==tenant && x.Id==job && x.LeaseId==lease,ct);
        if(row is null) return;
        row.CleanupAttempts++;
        string outcome;
        try
        {
            using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(15));
            // Provider must atomically tombstone this job identity and never remove shared or registered packages.
            // No package reference or arbitrary storage path is accepted from a caller.
            var receipt=await provider.CleanupAsync(row,timeout.Token);
            outcome=receipt.Status;
        }
        catch(Exception) when(!ct.IsCancellationRequested) { outcome="Pending"; }
        if(row.LeaseUntilUtc<=DateTimeOffset.UtcNow) return;
        if(string.Equals(outcome, "Cleaned", StringComparison.Ordinal))row.CleanupStatus="Cleaned";
        else if(string.Equals(outcome, "Protected", StringComparison.Ordinal) || row.CleanupAttempts>=8)row.CleanupStatus="Attention";
        else row.CleanupStatus="Pending";
        row.CleanupNextUtc=string.Equals(row.CleanupStatus, "Pending", StringComparison.Ordinal)?DateTimeOffset.UtcNow.AddSeconds(Math.Min(3600,30*Math.Pow(2,row.CleanupAttempts-1))):null;
        row.CleanupCompletedUtc=string.Equals(row.CleanupStatus, "Cleaned", StringComparison.Ordinal)?DateTimeOffset.UtcNow:null;
        row.LeaseId=null; row.LeaseUntilUtc=null; row.UpdatedUtc=DateTimeOffset.UtcNow;
        db.DrmPackagingAudits.Add(DrmPackagingAudit.Create(row,"Cleanup"+row.CleanupStatus,null));
        try { await db.SaveChangesAsync(ct); } catch(DbUpdateConcurrencyException) { /* Another worker won the concurrent update; the next reconciliation reads authoritative state. */ }
    }
}
