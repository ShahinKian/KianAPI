using Kian.InternetRadio.Api.Platform.Infrastructure;
using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Api.Platform;

// Abort only expired, known server-owned upload IDs. Never delete a completed original.
// Quota stays charged until the existing administrator reconciliation proves storage absence.
internal sealed class ClassroomMultipartCleanupWorker(IServiceScopeFactory scopes,IConfiguration config,ILogger<ClassroomMultipartCleanupWorker> logger):BackgroundService
{
    internal static IQueryable<MediaMultipartUpload> Due(MediaAssetDbContext db,DateTimeOffset now)=>
        db.MultipartUploads.Where(x=>x.ServerSourceSha256!=null && x.ExpiresUtc<now &&
            (x.NextRecoveryUtc==null || x.NextRecoveryUtc<=now));
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer=new PeriodicTimer(TimeSpan.FromMinutes(5));
        while(await timer.WaitForNextTickAsync(stoppingToken))
        {
            if(!config.GetValue<bool>("Learning:Interactive:CaptureMultipartCleanupEnabled"))continue;
            try
            {
                await using var scope=scopes.CreateAsyncScope();
                var db=scope.ServiceProvider.GetService<MediaAssetDbContext>();
                if(db is null)continue;
                var jobs=await Due(db,DateTimeOffset.UtcNow).AsNoTracking().OrderBy(x=>x.ExpiresUtc).Take(8).ToListAsync(stoppingToken);
                foreach(var job in jobs)
                {
                    try{await Cleanup(job.TenantId,job.AssetId,stoppingToken);}
                    catch(Exception ex) when(!stoppingToken.IsCancellationRequested)
                    // Deliberate redaction: provider/DB exceptions may include credentials or signed URLs.
#pragma warning disable S6667
                    {logger.LogWarning("Capture cleanup failed {AssetId}: {ErrorType}",job.AssetId,ex.GetType().Name);}
#pragma warning restore S6667
                }
            }
            catch(OperationCanceledException) when(stoppingToken.IsCancellationRequested){break;}
            // Deliberate redaction: provider/DB exceptions may include credentials or signed URLs.
#pragma warning disable S6667
            catch(Exception ex){logger.LogWarning("Capture cleanup sweep failed: {ErrorType}",ex.GetType().Name);}
#pragma warning restore S6667
        }
    }
    private async Task Cleanup(Guid tenant,Guid asset,CancellationToken ct)
    {
        await using var scope=scopes.CreateAsyncScope();
        var db=scope.ServiceProvider.GetRequiredService<MediaAssetDbContext>();
        var router=scope.ServiceProvider.GetService<MediaStorageRouter>();
        if(router is null)return;
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(45));
        var token=timeout.Token;
        var key=$"capture-multipart:{tenant:N}:{asset:N}";
        await db.Database.OpenConnectionAsync(token);
        var acquired=false;
        try
        {
            await using(var cmd=db.Database.GetDbConnection().CreateCommand())
            {
                cmd.CommandText="DECLARE @r int; EXEC @r=sp_getapplock @Resource=@key,@LockMode='Exclusive',@LockOwner='Session',@LockTimeout=0; SELECT @r;";
                var p=cmd.CreateParameter();p.ParameterName="@key";p.Value=key;cmd.Parameters.Add(p);
                acquired=Convert.ToInt32(await cmd.ExecuteScalarAsync(token), System.Globalization.CultureInfo.InvariantCulture)>=0;
            }
            if(!acquired)return;
            await CleanupLockedAsync(db,router,tenant,asset,token);
        }
        finally
        {
            try
            {
                if(acquired)
                {
                    await using var cmd=db.Database.GetDbConnection().CreateCommand();
                    cmd.CommandText="EXEC sp_releaseapplock @Resource=@key,@LockOwner='Session';";
                    var p=cmd.CreateParameter();p.ParameterName="@key";p.Value=key;cmd.Parameters.Add(p);
                    using var release=new CancellationTokenSource(TimeSpan.FromSeconds(5));
                    await cmd.ExecuteNonQueryAsync(release.Token);
                }
            }
            finally{await db.Database.CloseConnectionAsync();}
        }
    }

    private async Task CleanupLockedAsync(MediaAssetDbContext db,MediaStorageRouter router,Guid tenant,Guid asset,CancellationToken token)
    {
        var journal=await Due(db,DateTimeOffset.UtcNow).SingleOrDefaultAsync(x=>x.TenantId==tenant && x.AssetId==asset,token);
        var row=await db.Assets.SingleOrDefaultAsync(x=>x.TenantId==tenant && x.Id==asset && x.Status=="Pending",token);
        if(journal is null || row is null || !string.Equals(row.StorageKey, MultipartMediaStore.Key(tenant,asset), StringComparison.Ordinal))return;
        journal.NextRecoveryUtc=DateTimeOffset.UtcNow.AddHours(1);
        await db.SaveChangesAsync(token);
        var target=router.Resolve(row.StorageLocationCode);
        var store=new MultipartMediaStore(target.Client,target.Options);
        if(await store.ObjectSizeAsync(tenant,asset,token) is not null)return;
        if(string.IsNullOrEmpty(journal.UploadId))return; // ambiguous initiation requires operator investigation
        try{await store.AbortAsync(tenant,asset,journal.UploadId,token);}
        catch(Amazon.S3.AmazonS3Exception ex) when(string.Equals(ex.ErrorCode, "NoSuchUpload", StringComparison.Ordinal)){ /* Already aborted or completed; cleanup is idempotent. */ }
        if(await store.ObjectSizeAsync(tenant,asset,token) is not null)return;
        var prefix=$"tenants/{tenant:D}/assets/{asset:D}/";
        if(!await StorageDeletionGuard.IsSafeAsync(target,prefix,token))return;
        await using var tx=await db.Database.BeginTransactionAsync(token);
        row.Status="Rejected";row.ProcessingError="ExpiredCaptureMultipartAborted";
        db.MultipartUploads.Remove(journal);
        await db.SaveChangesAsync(token);await tx.CommitAsync(token);
        ClassroomOperationsMetrics.Record("multipart-cleanup","aborted");
        logger.LogInformation("Expired capture multipart aborted {AssetId}; quota retained pending reconciliation",asset);
    }
}
