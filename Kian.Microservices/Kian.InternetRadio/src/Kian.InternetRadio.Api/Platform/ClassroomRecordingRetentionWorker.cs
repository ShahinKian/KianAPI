#nullable enable
using System.Security.Claims;
using Kian.InternetRadio.Api.Tenancy;
using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;
namespace Kian.InternetRadio.Api.Platform;

internal sealed class ClassroomRecordingRetentionWorker(IServiceScopeFactory scopes,IConfiguration config,ILogger<ClassroomRecordingRetentionWorker> logger):BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer=new PeriodicTimer(TimeSpan.FromMinutes(1));
        while(await timer.WaitForNextTickAsync(stoppingToken))
        {
            if(!config.GetValue<bool>("Learning:Interactive:RecordingRetentionEnabled"))continue;
            try
            {
                await using var scope=scopes.CreateAsyncScope();
                var library=scope.ServiceProvider.GetService<LibraryDbContext>();
                if(library is null)continue;
                await ClassroomRecordingLifecycle.Sweep(scope.ServiceProvider.GetRequiredService<LearningDbContext>(),library,DateTimeOffset.UtcNow,stoppingToken);
                ClassroomOperationsMetrics.Record("retention-sweep","completed");
            }
            catch(OperationCanceledException) when(stoppingToken.IsCancellationRequested){break;}
            // Deliberate redaction: provider/DB exceptions may include credentials or signed URLs.
#pragma warning disable S6667
            catch(Exception ex){logger.LogWarning("Classroom retention reconciliation failed ({ErrorType}).",ex.GetType().Name);}
#pragma warning restore S6667
        }
    }
}
