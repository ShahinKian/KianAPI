#nullable enable
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using Kian.InternetRadio.Api.Tenancy;
using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;
namespace Kian.InternetRadio.Api.Platform;
// Reconciliation is deliberately opt-in. The provider may retain previously connected clients
// when unavailable; repeat removals rather than treating JWT expiry as disconnection.
internal sealed class ClassroomRevocationWorker(IServiceScopeFactory scopes,IConfiguration config,ILogger<ClassroomRevocationWorker> logger):BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer=new PeriodicTimer(TimeSpan.FromSeconds(10));
        while(await timer.WaitForNextTickAsync(stoppingToken))
        {
            if(!config.GetValue<bool>("Learning:Interactive:ReconciliationEnabled"))continue;
            try
            {
                await using var scope=scopes.CreateAsyncScope();
                var db=scope.ServiceProvider.GetRequiredService<LearningDbContext>();
                var access=scope.ServiceProvider.GetRequiredService<TenantAccess>();
                var factory=scope.ServiceProvider.GetRequiredService<IHttpClientFactory>();
                await Sweep(db,access,factory,config,stoppingToken);
            }
            catch(OperationCanceledException) when(stoppingToken.IsCancellationRequested){break;}
            // Deliberate redaction: provider/DB exceptions may include credentials or signed URLs.
#pragma warning disable S6667
            catch(Exception ex){logger.LogWarning("Classroom reconciliation failed ({ErrorType}).",ex.GetType().Name);}
#pragma warning restore S6667
        }
    }
    internal static async Task Sweep(LearningDbContext db,TenantAccess access,IHttpClientFactory factory,IConfiguration config,CancellationToken ct)
    {
        var key=config["Learning:Interactive:ApiKey"];var secret=config["Learning:Interactive:ApiSecret"];
        if(string.IsNullOrWhiteSpace(key) || key.Length>128 || string.IsNullOrEmpty(secret) || Encoding.UTF8.GetByteCount(secret)<32 ||
            !Uri.TryCreate(config["Learning:Interactive:AdminUrl"],UriKind.Absolute,out var endpoint) || !string.Equals(endpoint.Scheme, "https", StringComparison.Ordinal) ||
            !string.Equals(endpoint.AbsolutePath, "/", StringComparison.Ordinal) || endpoint.UserInfo.Length!=0 || endpoint.Query.Length!=0 || endpoint.Fragment.Length!=0)return;
        var now=DateTimeOffset.UtcNow;
        var candidates=await db.ClassroomParticipations.AsNoTracking().Where(x=>x.RuntimeCheckUtc!=null && x.RuntimeCheckUtc<=now)
            .OrderBy(x=>x.RuntimeCheckUtc).Take(32).ToListAsync(ct);
        foreach(var row in candidates)
        {
            ct.ThrowIfCancellationRequested();
            var stamp=DateTimeOffset.UtcNow;
            var query=db.ClassroomParticipations.Where(x=>x.TenantId==row.TenantId && x.CourseId==row.CourseId && x.SessionId==row.SessionId && x.UserId==row.UserId);
            // Compare-and-swap lease; no SQL transaction spans a provider request.
            if(await query.Where(x=>x.RuntimeCheckUtc==row.RuntimeCheckUtc).ExecuteUpdateAsync(s=>s.SetProperty(x=>x.RuntimeCheckUtc,(DateTimeOffset?)stamp.AddSeconds(60)),ct)!=1)continue;
            var principal=new ClaimsPrincipal(new ClaimsIdentity(new[]{new Claim(ClaimTypes.NameIdentifier,row.UserId.ToString(System.Globalization.CultureInfo.InvariantCulture))},"ClassroomReconciliation"));
            var grant=await ClassroomInteractiveEndpoints.Allowed(row.TenantId,row.CourseId,row.SessionId,db,access,principal,stamp,ct);
            if(config.GetValue<bool>("Learning:Interactive:Enabled") && row.RevokedUtc is null && grant is not null &&
                grant.Host==row.IssuedHost && grant.Publish==row.IssuedPublish)continue;
            await query.ExecuteUpdateAsync(s=>s.SetProperty(x=>x.RevokedUtc,x=>x.RevokedUtc??stamp).SetProperty(x=>x.HandRaised,false),ct);
            var room=$"kian-{row.TenantId:N}-{row.CourseId:N}-{row.SessionId:N}";
            using var request=new HttpRequestMessage(HttpMethod.Post,new Uri(endpoint,"/twirp/livekit.RoomService/RemoveParticipant"));
            request.Headers.Authorization=new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer",ClassroomRuntimeEndpoints.AdminToken(key,secret,room,stamp));
            request.Content=JsonContent.Create(new{room,identity=row.UserId.ToString(System.Globalization.CultureInfo.InvariantCulture)});
            using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);timeout.CancelAfter(TimeSpan.FromSeconds(5));
            try
            {
                using var client=factory.CreateClient("classroom-runtime");
                using var response=await client.SendAsync(request,HttpCompletionOption.ResponseHeadersRead,timeout.Token);
                // Keep reconciling revoked identities: earlier or refreshed provider tokens may permit rejoin.
                // No success claim or terminal state based only on the provider response.
            }
            catch(HttpRequestException){ /* Temporary provider failure; the next reconciliation retries. */ }
            catch(OperationCanceledException) when(!ct.IsCancellationRequested){ /* Cancellation is expected on this shutdown/timeout path. */ }
        }
    }
}
