using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Api.Platform.Infrastructure;

public sealed class DrmPackagingProcessor(LibraryDbContext db,MediaAssetDbContext media,IDrmLicenseProvider provider,
    IConfiguration config)
{
    private Task<bool> SourceCurrent(DrmPackagingJob row,CancellationToken ct)=>
        media.Assets.AnyAsync(x=>x.TenantId==row.TenantId && x.Id==row.AssetId && x.ContentId==row.ContentId &&
            x.Status=="Ready" && x.Sha256==row.SourceSha256,ct);
    public async Task<int> RunAsync(Guid tenant,Guid job,CancellationToken ct,Func<Task<bool>>? authorize=null)
    {
        if(!config.GetValue<bool>("MediaProtection:Drm:PackagingEnabled")) return 503;
        var now=DateTimeOffset.UtcNow;
        var lease=Guid.NewGuid();
        var row=await ClaimAsync(tenant,job,lease,now,ct);
        if(row is null) return 409;
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(20));
        var token=timeout.Token;
        try
        {
            if(row.DeadlineUtc<=DateTimeOffset.UtcNow) return await FinishAsync(row,409,true,ct,"DeadlineExceeded");
            if(!DrmProtection.ValidCode(row.ProviderCode) ||
                !config.GetValue<bool>($"MediaProtection:Drm:Providers:{row.ProviderCode}:Enabled"))
                return await FinishAsync(row,503,false,ct);
            if(!await SourceCurrent(row,token)) return await FinishAsync(row,409,true,ct,"SourceChanged");
            if(authorize is not null && !await authorize()) return await FinishAsync(row,403,false,ct);
            var receipt=await provider.PackageAsync(row,token);
            if(!await SourceCurrent(row,token)) return await FinishAsync(row,409,true,ct,"SourceChanged");
            if(authorize is not null && !await authorize()) return await FinishAsync(row,403,false,ct);
            return await PersistReceiptAsync(tenant,row,receipt.Status,receipt.PackageRef,token);
        }
        catch(DbUpdateConcurrencyException) { return 409; }
        catch(Exception) when(!ct.IsCancellationRequested)
        {
            db.ChangeTracker.Clear();
            var current=await db.DrmPackagingJobs.SingleOrDefaultAsync(x=>x.TenantId==tenant && x.Id==job && x.LeaseId==lease,ct);
            return current is null?409:await FinishAsync(current,502,false,ct);
        }
    }
    private async Task<DrmPackagingJob?> ClaimAsync(Guid tenant,Guid job,Guid lease,DateTimeOffset now,CancellationToken ct)
    {
        var claimed=await db.DrmPackagingJobs.Where(x=>x.TenantId==tenant && x.Id==job &&
            (x.Status=="Queued" || x.Status=="Processing") &&
            (x.NextAttemptUtc==null || x.NextAttemptUtc<=now) &&
            (x.LeaseUntilUtc==null || x.LeaseUntilUtc<=now))
            .ExecuteUpdateAsync(s=>s.SetProperty(x=>x.LeaseId,(Guid?)lease)
                .SetProperty(x=>x.LeaseUntilUtc,(DateTimeOffset?)now.AddSeconds(60)),ct);
        if(claimed!=1) return null;
        return await db.DrmPackagingJobs.SingleOrDefaultAsync(x=>x.TenantId==tenant && x.Id==job && x.LeaseId==lease,ct);
    }

    private async Task<int> FinishAsync(DrmPackagingJob row,int status,bool terminal,CancellationToken ct,string? reason=null)
    {
        if(row.LeaseUntilUtc<=DateTimeOffset.UtcNow) return 409;
        row.ConsecutiveFailures++;
        if(terminal || row.ConsecutiveFailures>=5) { row.Status="Failed"; row.FailureCode=reason??"RetryExhausted"; }
        row.NextAttemptUtc=string.Equals(row.Status, "Failed", StringComparison.Ordinal)?null:DateTimeOffset.UtcNow.AddSeconds(Math.Min(300,15*Math.Pow(2,row.ConsecutiveFailures-1)));
        row.LeaseId=null; row.LeaseUntilUtc=null; row.UpdatedUtc=DateTimeOffset.UtcNow;
        ScheduleCleanup(row);
        db.DrmPackagingAudits.Add(DrmPackagingAudit.Create(row,string.Equals(row.Status, "Failed", StringComparison.Ordinal)?"Failed":"RetryScheduled",null));
        try { await db.SaveChangesAsync(ct); }
        catch(DbUpdateConcurrencyException) { return 409; }
        return status;
    }

    private static void ScheduleCleanup(DrmPackagingJob row)
    {
        if(string.Equals(row.Status, "Failed", StringComparison.Ordinal) && row.PackageId is null &&
            (row.FailureCode is "DeadlineExceeded" or "SourceChanged" or "ProviderFailed" ||
             (string.Equals(row.FailureCode, "RetryExhausted", StringComparison.Ordinal) && row.RetryCount>=3)))
        {
            row.CleanupStatus="Pending"; row.CleanupNextUtc=DateTimeOffset.UtcNow.AddMinutes(2);
        }
    }

    private async Task<int> PersistReceiptAsync(Guid tenant,DrmPackagingJob row,string status,string? packageRef,CancellationToken token)
    {
        await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,token);
        if(row.LeaseUntilUtc<=DateTimeOffset.UtcNow) return 409;
        if(row.DeadlineUtc<=DateTimeOffset.UtcNow)
        {
            row.Status="Failed"; row.FailureCode="DeadlineExceeded";
        }
        else if(string.Equals(status, "Completed", StringComparison.Ordinal))
        {
            if(await db.DrmPackages.AnyAsync(x=>x.TenantId==tenant && x.ProviderCode==row.ProviderCode &&
                x.ProviderPackageRef==packageRef,token))
                { row.Status="Failed"; row.FailureCode="DuplicatePackage"; }
            else
            {
                var package=new DrmPackage{TenantId=tenant,ContentId=row.ContentId,AssetId=row.AssetId,ProviderCode=row.ProviderCode,
                    ProviderPackageRef=packageRef!,Scheme=row.Scheme,Widevine=row.Widevine,PlayReady=row.PlayReady,FairPlay=row.FairPlay,
                    CreatedBy=row.CreatedBy,CreatedUtc=DateTimeOffset.UtcNow,Status="Pending"};
                db.DrmPackages.Add(package); row.PackageId=package.Id; row.Status="Completed";
            }
        }
        else { row.Status=status; if(string.Equals(row.Status, "Failed", StringComparison.Ordinal)) row.FailureCode="ProviderFailed"; }
        row.ConsecutiveFailures=0;
        row.NextAttemptUtc=string.Equals(row.Status, "Processing", StringComparison.Ordinal)?DateTimeOffset.UtcNow.AddSeconds(30):null;
        row.LeaseId=null; row.LeaseUntilUtc=null; row.UpdatedUtc=DateTimeOffset.UtcNow;
        ScheduleCleanup(row);
        db.DrmPackagingAudits.Add(DrmPackagingAudit.Create(row,row.Status,null));
        await db.SaveChangesAsync(token); await tx.CommitAsync(token);
        return 200;
    }
}
