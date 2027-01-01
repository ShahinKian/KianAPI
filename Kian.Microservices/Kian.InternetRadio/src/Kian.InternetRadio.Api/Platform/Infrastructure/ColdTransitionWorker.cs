using Amazon.S3;
using Amazon.S3.Model;
using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Api.Platform.Infrastructure;

public sealed class ColdTransitionWorker(IServiceScopeFactory scopes,MediaStorageRouter router,IConfiguration config,
    ILogger<ColdTransitionWorker> logger) : BackgroundService
{
    private const string TagKey="kian-cold-class";
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer=new PeriodicTimer(TimeSpan.FromMinutes(1));
        do
        {
            if(config.GetValue<bool>("MediaMaintenance:ColdTransitionEnabled"))
            {
                try { await SweepAsync(stoppingToken); }
                catch(OperationCanceledException) when(stoppingToken.IsCancellationRequested) { break; }
                // Deliberate redaction: provider/DB exceptions may include credentials or signed URLs.
#pragma warning disable S6667
                catch(Exception ex) { logger.LogWarning("Cold transition sweep failed: {ErrorType}",ex.GetType().Name); }
#pragma warning restore S6667
            }
        } while(await timer.WaitForNextTickAsync(stoppingToken));
    }
    private async Task SweepAsync(CancellationToken ct)
    {
        await using var scope=scopes.CreateAsyncScope();
        var db=scope.ServiceProvider.GetRequiredService<MediaAssetDbContext>();
        var library=scope.ServiceProvider.GetRequiredService<LibraryDbContext>();
        var now=DateTimeOffset.UtcNow;
        await db.ColdTransitions.Where(x=>x.Status=="Tagging" && x.LeaseUntilUtc<=now && x.Attempts>=3)
            .ExecuteUpdateAsync(s=>s.SetProperty(x=>x.Status,"Failed").SetProperty(x=>x.Error,"AttemptsExhausted")
                .SetProperty(x=>x.LeaseId,(Guid?)null).SetProperty(x=>x.LeaseUntilUtc,(DateTimeOffset?)null),ct);
        var due=db.ColdTransitions.Where(x=>x.Attempts<3 && (x.Status=="Queued" ||
            (x.Status=="Tagging" && x.LeaseUntilUtc<=now)));
        var id=await due.OrderBy(x=>x.CreatedUtc).ThenBy(x=>x.Id).Select(x=>(Guid?)x.Id).FirstOrDefaultAsync(ct);
        if(id is null) return;
        var lease=Guid.NewGuid();
        if(await due.Where(x=>x.Id==id.Value).ExecuteUpdateAsync(s=>s.SetProperty(x=>x.Status,"Tagging")
            .SetProperty(x=>x.LeaseId,(Guid?)lease).SetProperty(x=>x.LeaseUntilUtc,(DateTimeOffset?)now.AddHours(5))
            .SetProperty(x=>x.Attempts,x=>x.Attempts+1),ct)!=1) return;
        var job=await db.ColdTransitions.AsNoTracking().SingleAsync(x=>x.Id==id.Value && x.LeaseId==lease,ct);
        using var deadline=CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(TimeSpan.FromHours(4));
        try
        {
            await ProcessAsync(db,library,job,deadline.Token);
            await Owned(db,job).ExecuteUpdateAsync(s=>s.SetProperty(x=>x.Status,"Tagged")
                .SetProperty(x=>x.TaggedObjects,job.ObjectCount).SetProperty(x=>x.TaggedUtc,(DateTimeOffset?)DateTimeOffset.UtcNow)
                .SetProperty(x=>x.Error,(string?)null).SetProperty(x=>x.LeaseId,(Guid?)null)
                .SetProperty(x=>x.LeaseUntilUtc,(DateTimeOffset?)null),ct);
        }
        catch(Exception ex) when(!ct.IsCancellationRequested)
        {
            await Owned(db,job).ExecuteUpdateAsync(s=>s.SetProperty(x=>x.Status,x=>x.Attempts>=3?"Failed":"Queued")
                .SetProperty(x=>x.Error,ex.GetType().Name).SetProperty(x=>x.LeaseId,(Guid?)null)
                .SetProperty(x=>x.LeaseUntilUtc,(DateTimeOffset?)null),ct);
            // Deliberate redaction: provider/DB exceptions may include credentials or signed URLs.
#pragma warning disable S6667
            logger.LogWarning("Cold transition failed: {JobId} {ErrorType}",job.Id,ex.GetType().Name);
#pragma warning restore S6667
        }
    }
    private static IQueryable<MediaColdTransition> Owned(MediaAssetDbContext db,MediaColdTransition job)=>
        db.ColdTransitions.Where(x=>x.Id==job.Id && x.Status=="Tagging" && x.LeaseId==job.LeaseId &&
            x.LeaseUntilUtc>DateTimeOffset.UtcNow);
    private async Task ProcessAsync(MediaAssetDbContext db,LibraryDbContext library,MediaColdTransition job,CancellationToken ct)
    {
        var source=await ColdTransitionEligibility.FindAsync(db,library,config,job.TenantId,job.Kind,job.ReplicaId,ct);
        if(source is null || source.AssetId!=job.AssetId || !string.Equals(source.LocationCode, job.LocationCode, StringComparison.Ordinal) ||
            source.ObjectCount!=job.ObjectCount || job.StorageClass is not ("GLACIER" or "DEEP_ARCHIVE") ||
            !config.GetValue<bool>($"Storage:Locations:{job.LocationCode}:ColdLifecycleConfigured"))
            throw new InvalidDataException("Archive or lifecycle eligibility changed.");
        var target=router.Resolve(job.LocationCode);
        // No bucket lifecycle modification. Only dedicated, registered replica objects.
        var objects=string.Equals(job.Kind, "Original", StringComparison.Ordinal)
            ? new Dictionary<string,long>(StringComparer.Ordinal){{source.Prefix,source.SizeBytes}}
            : (await MediaVariantRelocationEndpoints.Inventory(target,source.Prefix,source.SizeBytes,source.ObjectCount,ct))
                ?.ToDictionary(x=>source.Prefix+x.Key,x=>x.Value,StringComparer.Ordinal);
        if(objects is null || objects.Count!=job.ObjectCount) throw new InvalidDataException("Archive inventory mismatch.");
        int count=0;
        foreach(var item in objects.OrderBy(x=>x.Key,StringComparer.Ordinal))
        {
            ct.ThrowIfCancellationRequested();
            if(!config.GetValue<bool>("MediaMaintenance:ColdTransitionEnabled") ||
                !await Owned(db,job).AnyAsync(ct)) throw new InvalidOperationException("Transition stopped.");
            var metadata=await target.Client.GetObjectMetadataAsync(new GetObjectMetadataRequest
                { BucketName=target.Options.Bucket,Key=item.Key },ct);
            if(metadata.ContentLength!=item.Value) throw new InvalidDataException("Archive size mismatch.");
            var existingClass=metadata.StorageClass?.Value;
            if(existingClass is "GLACIER" or "DEEP_ARCHIVE" && !string.Equals(existingClass, job.StorageClass, StringComparison.Ordinal))
                throw new InvalidDataException("Conflicting storage class.");
            var response=await target.Client.GetObjectTaggingAsync(new GetObjectTaggingRequest
                { BucketName=target.Options.Bucket,Key=item.Key },ct);
            var tags=(response.Tagging??[]).ToList();
            var existing=tags.SingleOrDefault(x=>string.Equals(x.Key, TagKey, StringComparison.Ordinal));
            if(existing is not null && !string.Equals(existing.Value, job.StorageClass, StringComparison.Ordinal)) throw new InvalidDataException("Conflicting cold tag.");
            if(existing is null)
            {
                if(tags.Count>=10) throw new InvalidDataException("Object tag capacity exceeded.");
                tags.Add(new Tag{Key=TagKey,Value=job.StorageClass});
                await target.Client.PutObjectTaggingAsync(new PutObjectTaggingRequest
                    { BucketName=target.Options.Bucket,Key=item.Key,Tagging=new Tagging{TagSet=tags} },ct);
            }
            var verified=await target.Client.GetObjectTaggingAsync(new GetObjectTaggingRequest
                { BucketName=target.Options.Bucket,Key=item.Key },ct);
            if(verified.Tagging?.Count(x=>string.Equals(x.Key, TagKey, StringComparison.Ordinal) && string.Equals(x.Value, job.StorageClass, StringComparison.Ordinal))!=1)
                throw new InvalidDataException("Cold tag verification failed.");
            count++;
            if(count%100==0 || count==objects.Count)
                await Owned(db,job).ExecuteUpdateAsync(s=>s.SetProperty(x=>x.TaggedObjects,count),ct);
        }
    }
}
