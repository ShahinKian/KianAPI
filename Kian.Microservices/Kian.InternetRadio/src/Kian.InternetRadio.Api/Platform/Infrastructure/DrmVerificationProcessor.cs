#nullable enable
using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;
namespace Kian.InternetRadio.Api.Platform.Infrastructure;
public sealed class DrmVerificationProcessor(LibraryDbContext db,MediaAssetDbContext media,IDrmLicenseProvider provider,DrmStructuralVerifier verifier,IServiceScopeFactory scopes,IConfiguration config,DrmVerificationAuthorization authorization)
{
    private static bool Hash(string? s)=>s is {Length:64} && s.All(char.IsAsciiHexDigit);
    public async Task RunAsync(Guid tenant,Guid id,CancellationToken ct)
    {
        var now=DateTimeOffset.UtcNow; var lease=Guid.NewGuid();
        var job=await ClaimAsync(tenant,id,lease,now,ct);
        if(job is null) return;
        using var operation=CancellationTokenSource.CreateLinkedTokenSource(ct);
        using var monitorStop=CancellationTokenSource.CreateLinkedTokenSource(ct);
        var monitor=MonitorAsync(tenant,id,lease,job.ActorId,operation,monitorStop.Token);
        var work=operation.Token;
        try
        {
            await VerifyClaimedAsync(tenant,job,now,work);
        }
        catch(DbUpdateConcurrencyException) { /* Another worker won the concurrent update; the next reconciliation reads authoritative state. */ }
        catch(OperationCanceledException) when(operation.IsCancellationRequested && !ct.IsCancellationRequested)
        {
            var reason=await monitor;
            await RecordFailureAsync(tenant,id,lease,reason,ct);
        }
        catch(Exception ex) when(!ct.IsCancellationRequested)
        {
            await RecordFailureAsync(tenant,id,lease,ex,ct);
        }
        finally
        {
            await monitorStop.CancelAsync();
            await monitor;
        }
    }
    private async Task<DrmVerificationJob?> ClaimAsync(Guid tenant,Guid id,Guid lease,DateTimeOffset now,CancellationToken ct)
    {
        await using(var claimTx=await db.Database.BeginTransactionAsync(ct))
        {
        var claimed=await db.DrmVerificationJobs.Where(x=>x.TenantId==tenant && x.Id==id &&
            (x.Status=="Queued" || x.Status=="Processing") && (x.NextAttemptUtc==null || x.NextAttemptUtc<=now) &&
            (x.LeaseUntilUtc==null || x.LeaseUntilUtc<=now))
            .ExecuteUpdateAsync(s=>s.SetProperty(x=>x.Status,"Processing").SetProperty(x=>x.LeaseId,(Guid?)lease)
                .SetProperty(x=>x.LeaseUntilUtc,(DateTimeOffset?)now.AddMinutes(2)).SetProperty(x=>x.Attempts,x=>x.Attempts+1)
                .SetProperty(x=>x.FetchedArtifacts,0).SetProperty(x=>x.TotalArtifacts,0).SetProperty(x=>x.UpdatedUtc,now),ct);
        if(claimed!=1) return null;
        var job=await db.DrmVerificationJobs.SingleAsync(x=>x.TenantId==tenant && x.Id==id && x.LeaseId==lease,ct);
        db.DrmVerificationAudits.Add(DrmVerificationAudit.Create(job,"Claimed",0));
        await db.SaveChangesAsync(ct); await claimTx.CommitAsync(ct);
        return job;
        }
    }

    private async Task RecordFailureAsync(Guid tenant,Guid id,Guid lease,Exception? ex,CancellationToken ct)
    {
        if(ex is null) return;
        db.ChangeTracker.Clear();
        var current=await db.DrmVerificationJobs.SingleOrDefaultAsync(x=>x.TenantId==tenant && x.Id==id && x.LeaseId==lease,ct);
        if(current is null || current.LeaseUntilUtc<=DateTimeOffset.UtcNow) return;
        bool terminal=ex is InvalidDataException or System.Xml.XmlException or DrmVerificationDeniedException || current.Attempts>=5;
        current.Status=terminal?"Failed":"Queued";
        if(ex is DrmVerificationDeniedException)current.FailureCode="AuthorizationRevoked";
        else if(ex is DrmVerificationUnavailableException)current.FailureCode="AuthorizationUnavailable";
        else current.FailureCode=terminal?"VerificationFailed":"TransientFailure";
        current.NextAttemptUtc=terminal?null:DateTimeOffset.UtcNow.AddSeconds(30*Math.Pow(2,current.Attempts-1));
        current.LeaseId=null; current.LeaseUntilUtc=null; current.UpdatedUtc=DateTimeOffset.UtcNow;
        db.DrmVerificationAudits.Add(DrmVerificationAudit.Create(current,terminal?"Failed":"RetryScheduled",0));
        try { await db.SaveChangesAsync(ct); } catch(DbUpdateConcurrencyException) { /* Another worker won the concurrent update; the next reconciliation reads authoritative state. */ }
    }
    private async Task<Exception?> MonitorAsync(Guid tenant,Guid id,Guid lease,long actor,CancellationTokenSource operation,CancellationToken stop)
    {
        try
        {
            using var timer=new PeriodicTimer(TimeSpan.FromSeconds(3));
            var nextAuthorization=DateTimeOffset.UtcNow.AddSeconds(15);
            while(await timer.WaitForNextTickAsync(stop))
            {
                await using var scope=scopes.CreateAsyncScope();
                var check=scope.ServiceProvider.GetRequiredService<LibraryDbContext>();
                var now=DateTimeOffset.UtcNow;
                if(!config.GetValue<bool>("MediaProtection:Drm:VerificationWorkerEnabled") ||
                    !await check.DrmVerificationJobs.AsNoTracking().AnyAsync(x=>x.TenantId==tenant && x.Id==id &&
                        x.Status=="Processing" && x.LeaseId==lease && x.LeaseUntilUtc>now &&
                        check.DrmPackages.Any(p=>p.TenantId==tenant && p.Id==x.PackageId &&
                            (p.Status=="Pending" || p.Status=="Verified") && p.RowVersion==x.PackageVersion),stop))
                {
                    await operation.CancelAsync(); return null;
                }
                if(now>=nextAuthorization)
                {
                    await scope.ServiceProvider.GetRequiredService<DrmVerificationAuthorization>().EnsureAsync(tenant,actor,stop);
                    nextAuthorization=DateTimeOffset.UtcNow.AddSeconds(15);
                }
            }
        }
        catch(OperationCanceledException) when(stop.IsCancellationRequested) { /* Cancellation is expected on this shutdown/timeout path. */ }
        catch(Exception ex)
        {
            await operation.CancelAsync();
            return ex;
        }
        return null;
    }

    private async Task VerifyClaimedAsync(Guid tenant,DrmVerificationJob job,DateTimeOffset now,CancellationToken work)
    {
        if(job.Attempts>5 || job.CreatedUtc.AddDays(1)<=now) throw new InvalidDataException("Job expired.");
        await authorization.EnsureAsync(tenant,job.ActorId,work);
        var row=await db.DrmPackages.SingleAsync(x=>x.TenantId==tenant && x.Id==job.PackageId,work);
        if(row.Status is not ("Pending" or "Verified") || !row.RowVersion.SequenceEqual(job.PackageVersion))
            throw new InvalidDataException("Package changed.");
        var source=await media.Assets.AsNoTracking().SingleOrDefaultAsync(x=>x.TenantId==tenant && x.Id==row.AssetId &&
            x.ContentId==row.ContentId && x.Status=="Ready",work);
        if(source is null || !Hash(source.Sha256)) throw new InvalidDataException("Source invalid.");
        var attestation=await provider.VerifyAsync(row,source.Sha256!,work);
        if(!attestation.Encrypted || attestation.TenantId!=tenant || attestation.AssetId!=row.AssetId ||
            !string.Equals(attestation.PackageRef, row.ProviderPackageRef, StringComparison.Ordinal) || !string.Equals(attestation.Scheme, row.Scheme, StringComparison.Ordinal) ||
            attestation.Widevine!=row.Widevine || attestation.PlayReady!=row.PlayReady || attestation.FairPlay!=row.FairPlay ||
            !string.Equals(attestation.SourceSha256,source.Sha256,StringComparison.OrdinalIgnoreCase) || !Hash(attestation.PackageSha256) ||
            (string.Equals(row.Status, "Verified", StringComparison.Ordinal) && (!string.Equals(row.PackageSha256,attestation.PackageSha256,StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(row.SourceSha256,source.Sha256,StringComparison.OrdinalIgnoreCase))))
            throw new InvalidDataException("Attestation mismatch.");
        Task Progress(int fetched,int total)=>UpdateProgressAsync(job,fetched,total,work);
        var evidence=await verifier.VerifyAsync(row,attestation.PackageSha256,work,true,Progress);
        if(!await media.Assets.AnyAsync(x=>x.TenantId==tenant && x.Id==row.AssetId && x.ContentId==row.ContentId &&
            x.Status=="Ready" && x.Sha256==source.Sha256,work)) throw new InvalidDataException("Source changed.");
        await authorization.EnsureAsync(tenant,job.ActorId,work);
        work.ThrowIfCancellationRequested();
        if(job.CreatedUtc.AddDays(1)<=DateTimeOffset.UtcNow) throw new InvalidDataException("Job expired.");
        if(job.LeaseUntilUtc<=DateTimeOffset.UtcNow) return;
        row.SourceSha256=source.Sha256!.ToUpperInvariant(); row.PackageSha256=attestation.PackageSha256.ToUpperInvariant();
        if(string.Equals(row.Status, "Pending", StringComparison.Ordinal)) { row.Status="Verified"; row.VerifiedUtc=DateTimeOffset.UtcNow; row.VerifiedBy=job.ActorId; }
        DrmStructuralEvidence.Record(row,row.PackageSha256!,job.ActorId,evidence);
        job.Status="Completed"; job.FailureCode=null; job.NextAttemptUtc=null; job.LeaseId=null; job.LeaseUntilUtc=null;
        job.UpdatedUtc=DateTimeOffset.UtcNow;
        db.DrmVerificationAudits.Add(DrmVerificationAudit.Create(job,"Completed",0));
        await db.SaveChangesAsync(work);
    }

    private async Task UpdateProgressAsync(DrmVerificationJob job,int fetched,int total,CancellationToken work)
    {
        work.ThrowIfCancellationRequested();
        if(job.LeaseUntilUtc<=DateTimeOffset.UtcNow || job.CreatedUtc.AddDays(1)<=DateTimeOffset.UtcNow) throw new DbUpdateConcurrencyException();
        job.FetchedArtifacts=fetched; job.TotalArtifacts=total; job.UpdatedUtc=DateTimeOffset.UtcNow;
        job.LeaseUntilUtc=job.UpdatedUtc.AddMinutes(2);
        await db.SaveChangesAsync(work);
    }
}
