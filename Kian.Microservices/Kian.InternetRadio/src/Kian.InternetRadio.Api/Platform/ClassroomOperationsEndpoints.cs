using System.Security.Claims;
using Kian.InternetRadio.Api.Tenancy;
using Kian.InternetRadio.Api.Platform.Infrastructure;
using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Api.Platform;

// Tenant-scoped backlog, not a public infrastructure probe. No remote calls from this endpoint.
internal static class ClassroomOperationsEndpoints
{
    internal static void Map(WebApplication app)=>app.MapGet("/api/v1/tenants/{tenant:guid}/learning/operations/classroom",Read)
        .RequireAuthorization("PlatformAdmin").RequireRateLimiting("tenant-api");
    internal static string[] Alerts(int unknown,int exhausted,int overdue,int archive,int? expired,int? transfers)
    {
        var alerts=new List<string>();
        if(unknown>0)alerts.Add("capture-start-unresolved");
        if(exhausted>0)alerts.Add("capture-stop-exhausted");
        if(overdue>0)alerts.Add("capture-terminal-evidence-overdue");
        if(archive>0)alerts.Add("archive-pending");
        if(expired>0)alerts.Add("multipart-expired");
        if(transfers>0)alerts.Add("multipart-recovery-exhausted");
        if(expired is null || transfers is null)alerts.Add("media-status-unavailable");
        return alerts.ToArray();
    }
    // Configuration flags, not proof of runtime health or authorization to perform an operation.
    internal static object Capabilities(IConfiguration config)=>new
    {
        interactive=config.GetValue<bool>("Learning:Interactive:Enabled"),
        capture=config.GetValue<bool>("Learning:Interactive:CaptureEnabled"),
        captureImport=config.GetValue<bool>("Learning:Interactive:CaptureImportEnabled"),
        recordingImport=config.GetValue<bool>("Learning:Interactive:RecordingImportEnabled"),
        archive=config.GetValue<bool>("Learning:Interactive:ArchiveEnabled"),
        archiveOriginal=config.GetValue<bool>("Learning:Interactive:ArchiveOriginalEnabled"),
        automaticStop=config.GetValue<bool>("Learning:Interactive:CaptureAutomaticStopEnabled"),
        automaticMultipartRecovery=config.GetValue<bool>("Learning:Interactive:CaptureAutomaticMultipartRecoveryEnabled"),
        multipartCleanup=config.GetValue<bool>("Learning:Interactive:CaptureMultipartCleanupEnabled"),
        retention=config.GetValue<bool>("Learning:Interactive:RecordingRetentionEnabled"),
        metricsExport=config.GetValue<bool>("Telemetry:Metrics:Enabled")
    };
    private static async Task<IResult> Read(Guid tenant,LearningDbContext learning,TenantAccess access,ClaimsPrincipal user,
        HttpContext http,IConfiguration config,CancellationToken ct)
    {
        http.Response.Headers.CacheControl="private, no-store";
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(10));
        var token=timeout.Token;
        var now=DateTimeOffset.UtcNow;
        try
        {
            if(!await access.MemberCompanies(user).AnyAsync(x=>x.PublicId==tenant,token))return Results.NotFound();
            var captures=learning.ClassroomCaptures.AsNoTracking().Where(x=>x.TenantId==tenant && x.TerminalEvidenceUtc==null);
            var unknown=await captures.CountAsync(x=>x.ProviderId==null && x.UpdatedUtc<=now.AddMinutes(-2),token);
            var exhausted=await captures.CountAsync(x=>x.AutomaticStopAttempts>=12,token);
            var stopAccepted=await captures.CountAsync(x=>x.State=="StopAccepted" && x.UpdatedUtc<=now.AddMinutes(-5),token);
            var archive=await learning.ClassroomRecordings.CountAsync(x=>x.TenantId==tenant && x.WithdrawnUtc!=null && x.ArchivedUtc==null,token);
            var media=http.RequestServices.GetService<MediaAssetDbContext>();
            int? pending=null,expired=null,transferExhausted=null;
            if(media is not null)
            {
                var journals=media.MultipartUploads.AsNoTracking().Where(x=>x.TenantId==tenant && x.ServerSourceSha256!=null);
                pending=await journals.CountAsync(token);
                expired=await journals.CountAsync(x=>x.ExpiresUtc<=now,token);
                transferExhausted=await journals.CountAsync(x=>x.RecoveryAttempts>=8,token);
            }
            var alerts=Alerts(unknown,exhausted,stopAccepted,archive,expired,transferExhausted);
            return Results.Ok(new{alerts,asOfUtc=now,contractVersion=1,capabilities=Capabilities(config),learningDatabaseReachable=true,mediaDatabaseReachable=media!=null,
                providerConfigured=ClassroomCaptureEndpoints.Settings(http.RequestServices,config)!=null,
                storageRouterConfigured=http.RequestServices.GetService<MediaStorageRouter>()!=null,
                providerRuntimeVerified=false,storageRuntimeVerified=false,
                unknownCaptureStarts=unknown,exhaustedStops=exhausted,overdueStopEvidence=stopAccepted,pendingArchives=archive,
                pendingTransfers=pending,expiredTransfers=expired,exhaustedTransfers=transferExhausted});
        }
        catch(OperationCanceledException) when(!ct.IsCancellationRequested){return Results.StatusCode(503);}
        catch(System.Data.Common.DbException){return Results.StatusCode(503);}
    }
}
