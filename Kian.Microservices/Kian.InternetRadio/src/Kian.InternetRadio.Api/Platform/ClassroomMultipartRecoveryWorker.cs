using Kian.InternetRadio.Api.Platform.Infrastructure;
using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Api.Platform;

// Resume previously authorized, reserved private imports only; never initiate a new capture or reserve a new asset.
internal sealed class ClassroomMultipartRecoveryWorker(IServiceScopeFactory scopes,IConfiguration config,ILogger<ClassroomMultipartRecoveryWorker> logger):BackgroundService
{
    internal static IQueryable<MediaMultipartUpload> Due(MediaAssetDbContext db,DateTimeOffset now)=>
        db.MultipartUploads.Where(x=>x.ServerSourceSha256!=null && x.ExpiresUtc>now && x.RecoveryAttempts<8 &&
            (x.NextRecoveryUtc==null || x.NextRecoveryUtc<=now));
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer=new PeriodicTimer(TimeSpan.FromMinutes(2));
        while(await timer.WaitForNextTickAsync(stoppingToken))
        {
            if(!config.GetValue<bool>("Learning:Interactive:CaptureAutomaticMultipartRecoveryEnabled") ||
                !config.GetValue<bool>("Learning:Interactive:CaptureDurableMultipartEnabled") ||
                !config.GetValue<bool>("Learning:Interactive:CaptureMultipartEnabled") ||
                !config.GetValue<bool>("Learning:Interactive:CaptureStreamingImportEnabled") ||
                !config.GetValue<bool>("Learning:Interactive:CaptureImportEnabled") ||
                !config.GetValue<bool>("Learning:Interactive:RecordingImportEnabled"))continue;
            try
            {
                await using var scope=scopes.CreateAsyncScope();
                var db=scope.ServiceProvider.GetService<MediaAssetDbContext>();
                if(db is null)continue;
                var jobs=await Due(db,DateTimeOffset.UtcNow).AsNoTracking().OrderBy(x=>x.NextRecoveryUtc).ThenBy(x=>x.AssetId)
                    .Take(4).ToListAsync(stoppingToken);
                foreach(var job in jobs)
                {
                    try{await Recover(job,stoppingToken);}
                    catch(Exception ex) when(!stoppingToken.IsCancellationRequested)
                    // Deliberate redaction: provider/DB exceptions may include credentials or signed URLs.
#pragma warning disable S6667
                    {logger.LogWarning("Classroom multipart recovery failed for {AssetId}: {ErrorType}",job.AssetId,ex.GetType().Name);}
#pragma warning restore S6667
                    finally
                    {
                        if(!stoppingToken.IsCancellationRequested)
                            await db.MultipartUploads.Where(x=>x.TenantId==job.TenantId && x.AssetId==job.AssetId && x.ServerSourceSha256!=null && x.RowVersion==job.RowVersion)
                                .ExecuteUpdateAsync(s=>s.SetProperty(x=>x.NextRecoveryUtc,(DateTimeOffset?)DateTimeOffset.UtcNow.AddMinutes(15)),stoppingToken);
                    }
                }
            }
            catch(OperationCanceledException) when(stoppingToken.IsCancellationRequested){break;}
            // Deliberate redaction: provider/DB exceptions may include credentials or signed URLs.
#pragma warning disable S6667
            catch(Exception ex){logger.LogWarning("Classroom multipart sweep failed: {ErrorType}",ex.GetType().Name);}
#pragma warning restore S6667
        }
    }
    private async Task Recover(MediaMultipartUpload job,CancellationToken ct)
    {
        await using var scope=scopes.CreateAsyncScope();
        var services=scope.ServiceProvider;
        var db=services.GetRequiredService<MediaAssetDbContext>();
        var learning=services.GetRequiredService<LearningDbContext>();
        var library=services.GetService<LibraryDbContext>();
        var router=services.GetService<MediaStorageRouter>();
        var quota=services.GetService<MediaStorageQuota>();
        if(library is null || router is null || quota is null)return;
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromMinutes(30));
        var token=timeout.Token;
        var asset=await db.Assets.AsNoTracking().SingleOrDefaultAsync(x=>x.TenantId==job.TenantId && x.Id==job.AssetId && x.Status=="Pending",token);
        var capture=await learning.ClassroomCaptures.AsNoTracking().SingleOrDefaultAsync(x=>x.TenantId==job.TenantId && x.Id==job.AssetId,token);
        if(asset is null || capture is null || capture.ImportRecordingId is not Guid recording || capture.TerminalStatus!=3 ||
            capture.ReportedBytes!=asset.SizeBytes)return;
        async Task<bool> Allowed(CancellationToken cancellation)
        {
            var now=DateTimeOffset.UtcNow;
            return await learning.Courses.AnyAsync(x=>x.TenantId==capture.TenantId && x.Id==capture.CourseId && x.Status=="Published",cancellation) &&
                await learning.ClassroomSessions.AnyAsync(x=>x.TenantId==capture.TenantId && x.CourseId==capture.CourseId &&
                    x.Id==capture.SessionId && x.Status!="Cancelled" && x.EndsUtc<=now,cancellation) &&
                await learning.ClassroomRecordings.AnyAsync(x=>x.TenantId==capture.TenantId && x.CourseId==capture.CourseId &&
                    x.SessionId==capture.SessionId && x.Id==recording && x.ContentId==asset.ContentId && x.Status=="Requested" &&
                    x.WithdrawnUtc==null && x.RetainUntilUtc>now,cancellation);
        }
        if(!await Allowed(token))return;
        var path=ClassroomCaptureImport.SourcePath(config["Learning:Interactive:CaptureImportRoot"],capture.TenantId,capture.CourseId,capture.SessionId,capture.Id);
        if(path is null)return;
        await using var source=await ClassroomCaptureImport.OpenSource(path,asset.SizeBytes,token);
        if(source is null)return;
        var digest=Convert.ToHexString(await System.Security.Cryptography.SHA256.HashDataAsync(source,token)).ToLowerInvariant();
        if(!string.Equals(digest, job.ServerSourceSha256, StringComparison.Ordinal))return;
        source.Position=0;
        var result=await DurableCaptureMultipart.Transfer(asset.TenantId,asset.ContentId,asset.Id,asset.Name,asset.ContentType,
            asset.SizeBytes,source,digest,db,library,router,quota,config,token,true,Allowed);
        ClassroomOperationsMetrics.Record("multipart-recovery",(result as IStatusCodeHttpResult)?.StatusCode==200?"completed":"deferred");
        logger.LogInformation("Classroom multipart recovery {AssetId}: {Status}",asset.Id,(result as IStatusCodeHttpResult)?.StatusCode);
    }
}
