#nullable enable
using System.Security.Claims;
using Kian.InternetRadio.Api.Tenancy;
using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;
namespace Kian.InternetRadio.Api.Platform;
// Retention closes educational access and archives classified content. Never deletes objects.
internal static class ClassroomRecordingLifecycle
{
    internal static void Map(RouteGroupBuilder room)
    {
        room.MapPost("/recordings/{recording:guid}/withdraw",Withdraw);
        room.MapGet("/recordings/cleanup-candidates",Candidates);
    }
    public sealed record Withdrawal(string Reason);
    private static async Task<IResult> Withdraw(Guid tenant,Guid course,Guid session,Guid recording,Withdrawal input,LearningDbContext db,TenantAccess access,ClaimsPrincipal user,HttpContext http,CancellationToken ct)
    {
        http.Response.Headers.CacheControl="private, no-store";
        var actor=AudienceEntitlement.Actor(user);
        if(actor<=0 || await LearningEndpoints.Allowed(db,access,user,tenant,course,true,ct) is null)return Results.NotFound();
        if(string.IsNullOrWhiteSpace(input.Reason)||input.Reason.Length>500)return Results.BadRequest();
        var now=DateTimeOffset.UtcNow;var reason=input.Reason.Trim();
        var query=db.ClassroomRecordings.Where(x=>x.TenantId==tenant && x.CourseId==course && x.SessionId==session && x.Id==recording);
        if(!await query.AnyAsync(ct))return Results.NotFound();
        await query.Where(x=>x.WithdrawnUtc==null).ExecuteUpdateAsync(s=>s.SetProperty(x=>x.WithdrawnUtc,(DateTimeOffset?)now)
            .SetProperty(x=>x.WithdrawnBy,(long?)actor).SetProperty(x=>x.WithdrawalReason,reason).SetProperty(x=>x.CleanupCheckUtc,(DateTimeOffset?)now),ct);
        return Results.NoContent();
    }
    private static async Task<IResult> Candidates(Guid tenant,Guid course,Guid session,LearningDbContext db,TenantAccess access,ClaimsPrincipal user,HttpContext http,CancellationToken ct)
    {
        http.Response.Headers.CacheControl="private, no-store";
        if(await LearningEndpoints.Allowed(db,access,user,tenant,course,true,ct) is null)return Results.NotFound();
        var now=DateTimeOffset.UtcNow;
        var rows=await db.ClassroomRecordings.AsNoTracking().Where(x=>x.TenantId==tenant && x.CourseId==course && x.SessionId==session &&
            (x.WithdrawnUtc!=null || x.RetainUntilUtc<=now)).OrderBy(x=>x.RequestedUtc).Take(5)
            .Select(x=>new{x.Id,x.ContentId,x.AssetId,x.WithdrawnUtc,x.WithdrawnBy,x.WithdrawalReason,x.ArchivedUtc,x.CleanupCheckUtc}).ToListAsync(ct);
        return Results.Ok(new{items=rows,physicalDeletionVerified=false});
    }
    internal static async Task Sweep(LearningDbContext db,LibraryDbContext library,DateTimeOffset now,CancellationToken ct)
    {
        var due=await db.ClassroomRecordings.AsNoTracking().Where(x=>x.WithdrawnUtc==null && x.RetainUntilUtc<=now)
            .OrderBy(x=>x.RetainUntilUtc).Take(32).Select(x=>new{x.TenantId,x.CourseId,x.SessionId,x.Id}).ToListAsync(ct);
        foreach(var row in due)
            await db.ClassroomRecordings.Where(x=>x.TenantId==row.TenantId && x.CourseId==row.CourseId && x.SessionId==row.SessionId && x.Id==row.Id &&
                x.WithdrawnUtc==null && x.RetainUntilUtc<=now).ExecuteUpdateAsync(s=>s.SetProperty(x=>x.WithdrawnUtc,(DateTimeOffset?)now)
                    .SetProperty(x=>x.WithdrawalReason,"Retention expired").SetProperty(x=>x.CleanupCheckUtc,(DateTimeOffset?)now),ct);
        var candidates=await db.ClassroomRecordings.AsNoTracking().Where(x=>x.WithdrawnUtc!=null && x.ArchivedUtc==null && x.CleanupCheckUtc<=now)
            .OrderBy(x=>x.CleanupCheckUtc).Take(32).ToListAsync(ct);
        foreach(var row in candidates)
        {
            var query=db.ClassroomRecordings.Where(x=>x.TenantId==row.TenantId && x.CourseId==row.CourseId && x.SessionId==row.SessionId && x.Id==row.Id);
            if(await query.Where(x=>x.ArchivedUtc==null && x.CleanupCheckUtc==row.CleanupCheckUtc)
                .ExecuteUpdateAsync(s=>s.SetProperty(x=>x.CleanupCheckUtc,(DateTimeOffset?)now.AddMinutes(5)),ct)!=1)continue;
            // Do not touch ordinary content, even if a legacy import was linked before classification.
            await library.Contents.Where(x=>x.TenantId==row.TenantId && x.Id==row.ContentId && x.ClassroomPrivate && x.Status=="Draft")
                .ExecuteUpdateAsync(s=>s.SetProperty(x=>x.Status,"Archived"),ct);
            if(await library.Contents.AnyAsync(x=>x.TenantId==row.TenantId && x.Id==row.ContentId && x.ClassroomPrivate && x.Status=="Archived",ct))
                await query.Where(x=>x.ArchivedUtc==null).ExecuteUpdateAsync(s=>s.SetProperty(x=>x.ArchivedUtc,(DateTimeOffset?)now).SetProperty(x=>x.CleanupCheckUtc,(DateTimeOffset?)null),ct);
        }
    }
}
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
            }
            catch(OperationCanceledException) when(stoppingToken.IsCancellationRequested){break;}
            catch(Exception ex){logger.LogWarning("Classroom retention reconciliation failed ({ErrorType}).",ex.GetType().Name);}
        }
    }
}
