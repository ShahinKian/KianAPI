#nullable enable
using System.Net.Http.Json;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Kian.InternetRadio.Api.Tenancy;
using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;
namespace Kian.InternetRadio.Api.Platform;
// One capture attempt per session. Ambiguous starts never retried automatically.
internal static class ClassroomCaptureEndpoints
{
    internal static void Map(RouteGroupBuilder room)
    {
        room.MapPost("/capture/start",Start);
        room.MapPost("/capture/stop",Stop);
        room.MapGet("/capture",Read);
        ClassroomCaptureImport.Map(room);
    }
    private static IQueryable<ClassroomCapture> Rows(LearningDbContext db,Guid tenant,Guid course,Guid session)=>
        db.ClassroomCaptures.Where(x=>x.TenantId==tenant && x.CourseId==course && x.SessionId==session);
    internal sealed record Provider(Uri Endpoint,string Key,string Secret,IHttpClientFactory Factory);
    internal static Provider? Settings(IServiceProvider services,IConfiguration config)
    {
        var key=config["Learning:Interactive:ApiKey"];var secret=config["Learning:Interactive:ApiSecret"];
        var factory=services.GetService<IHttpClientFactory>();
        if(factory is null || string.IsNullOrWhiteSpace(key) || key.Length>128 || string.IsNullOrEmpty(secret) || Encoding.UTF8.GetByteCount(secret)<32 ||
            !Uri.TryCreate(config["Learning:Interactive:AdminUrl"],UriKind.Absolute,out var endpoint) || !string.Equals(endpoint.Scheme, "https", StringComparison.Ordinal) ||
            !string.Equals(endpoint.AbsolutePath, "/", StringComparison.Ordinal) || endpoint.UserInfo.Length!=0 || endpoint.Query.Length!=0 || endpoint.Fragment.Length!=0)return null;
        return new(endpoint,key,secret,factory);
    }
    private static string B64(byte[] b)=>Convert.ToBase64String(b).TrimEnd('=').Replace('+','-').Replace('/','_');
    private static string Token(Provider p)
    {
        var now=DateTimeOffset.UtcNow;
        var body=B64(Encoding.UTF8.GetBytes("{\"alg\":\"HS256\",\"typ\":\"JWT\"}"))+"."+B64(JsonSerializer.SerializeToUtf8Bytes(
            new{iss=p.Key,nbf=now.ToUnixTimeSeconds(),exp=now.AddSeconds(30).ToUnixTimeSeconds(),video=new{roomRecord=true}}));
        return body+"."+B64(HMACSHA256.HashData(Encoding.UTF8.GetBytes(p.Secret),Encoding.UTF8.GetBytes(body)));
    }
    internal static string OutputPath(Guid tenant,Guid course,Guid session,Guid id)=>$"classroom/{tenant:N}/{course:N}/{session:N}/{id:N}.mp4";
    internal static async Task<string?> Call(Provider p,string method,object payload,string room,string? expectedId,CancellationToken ct)
    {
        using var request=new HttpRequestMessage(HttpMethod.Post,new Uri(p.Endpoint,"/twirp/livekit.Egress/"+method));
        request.Headers.Authorization=new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer",Token(p));
        request.Content=JsonContent.Create(payload);
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);timeout.CancelAfter(TimeSpan.FromSeconds(10));
        try
        {
            using var client=p.Factory.CreateClient("classroom-runtime");
            using var response=await client.SendAsync(request,HttpCompletionOption.ResponseHeadersRead,timeout.Token);
            if(!response.IsSuccessStatusCode || response.Content.Headers.ContentLength>65536)return null;
            await using var stream=await response.Content.ReadAsStreamAsync(timeout.Token);
            using var buffer=new MemoryStream();var bytes=new byte[4096];int n;
            while((n=await stream.ReadAsync(bytes.AsMemory(),timeout.Token))!=0)
            {
                if(buffer.Length+n>65536)
                {
                    return null;
                }
                await buffer.WriteAsync(bytes.AsMemory(0,n),timeout.Token);
            }
            using var json=JsonDocument.Parse(buffer.ToArray());var r=json.RootElement;
            if(r.ValueKind!=JsonValueKind.Object)return null;
            static string? Field(JsonElement r,string a,string b)=> (r.TryGetProperty(a,out var v)||r.TryGetProperty(b,out v))&&v.ValueKind==JsonValueKind.String?v.GetString():null;
            var id=Field(r,"egress_id","egressId");
            if(id is not {Length:>0 and <=100} || !id.All(ch=>char.IsAsciiLetterOrDigit(ch)||ch=='_'||ch=='-') ||
                !string.Equals(Field(r,"room_name","roomName"), room, StringComparison.Ordinal) || (expectedId!=null && !string.Equals(id, expectedId, StringComparison.Ordinal)))return null;
            return id;
        }
        catch(HttpRequestException){return null;}
        catch(JsonException){return null;}
        catch(OperationCanceledException) when(!ct.IsCancellationRequested){return null;}
    }
    public sealed record StartInput(bool NoticeAndRightsConfirmed);
    private static async Task<IResult> Start(Guid tenant,Guid course,Guid session,StartInput input,LearningDbContext db,TenantAccess access,ClaimsPrincipal user,HttpContext http,IConfiguration config,CancellationToken ct)
    {
        http.Response.Headers.CacheControl="private, no-store";
        if(!config.GetValue<bool>("Learning:Interactive:CaptureEnabled") || !config.GetValue<bool>("Learning:Interactive:Enabled"))return Results.NotFound();
        var actor=AudienceEntitlement.Actor(user);
        if(actor<=0 || await LearningEndpoints.Allowed(db,access,user,tenant,course,true,ct) is not {Status:"Published"})return Results.NotFound();
        if(!input.NoticeAndRightsConfirmed)return Results.BadRequest();
        var p=Settings(http.RequestServices,config);if(p is null)return Results.StatusCode(503);
        var now=DateTimeOffset.UtcNow;
        var row=new ClassroomCapture{TenantId=tenant,CourseId=course,SessionId=session,RequestedBy=actor,RequestedUtc=now,UpdatedUtc=now};
        await using(var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct))
        {
            if(!await db.ClassroomSessions.AnyAsync(x=>x.TenantId==tenant && x.CourseId==course && x.Id==session && x.Status=="Scheduled" && x.Mode!="Physical" && x.StartsUtc<=now && x.EndsUtc>now,ct) ||
                !await db.ClassroomInteractivePolicies.AnyAsync(x=>x.TenantId==tenant && x.CourseId==course && x.SessionId==session && x.Enabled,ct))return Results.NotFound();
            if(await Rows(db,tenant,course,session).AnyAsync(ct))return Results.Conflict();
            db.ClassroomCaptures.Add(row);
            try{await db.SaveChangesAsync(ct);await tx.CommitAsync(ct);}catch(DbUpdateException){return Results.Conflict();}
        }
        var room=$"kian-{tenant:N}-{course:N}-{session:N}";
        // Operator configures private default Egress storage; no credentials or arbitrary paths from caller.
        var id=await Call(p,"StartEgress",new{room_name=room,template=new{layout="grid"},outputs=new[]{new{file=new{file_type="MP4",filepath=OutputPath(tenant,course,session,row.Id),disable_manifest=true}}}},room,null,ct);
        var state=id is null?"Uncertain":"Accepted";
        // Never overwrite a reconciliation result after a delayed provider response.
        var changed=await Rows(db,tenant,course,session).Where(x=>x.Id==row.Id && x.State=="Starting" &&
            x.ProviderId==null && x.TerminalEvidenceUtc==null && x.UpdatedUtc==now)
            .ExecuteUpdateAsync(s=>s.SetProperty(x=>x.State,state).SetProperty(x=>x.ProviderId,id)
                .SetProperty(x=>x.UpdatedUtc,DateTimeOffset.UtcNow),ct);
        if(changed!=1)return Results.Conflict();
        return id is null?Results.StatusCode(502):Results.Ok(new{row.Id,State=state,captureVerified=false});
    }
    private static async Task<IResult> Stop(Guid tenant,Guid course,Guid session,LearningDbContext db,TenantAccess access,ClaimsPrincipal user,HttpContext http,IConfiguration config,CancellationToken ct)
    {
        http.Response.Headers.CacheControl="private, no-store";
        if(await LearningEndpoints.Allowed(db,access,user,tenant,course,true,ct) is null)return Results.NotFound();
        var p=Settings(http.RequestServices,config);if(p is null)return Results.StatusCode(503);
        var query=Rows(db,tenant,course,session);
        var row=await query.AsNoTracking().SingleOrDefaultAsync(ct);
        if(row?.ProviderId is null)return Results.NotFound();
        if(row.TerminalEvidenceUtc!=null)return Results.NoContent();
        if(string.Equals(row.State, "StopAccepted", StringComparison.Ordinal))return Results.NoContent();
        var stamp=DateTimeOffset.UtcNow;
        if(await query.Where(x=>x.Id==row.Id && x.UpdatedUtc==row.UpdatedUtc && x.TerminalEvidenceUtc==null && (x.State=="Accepted" || x.State=="StopUncertain")).ExecuteUpdateAsync(s=>s.SetProperty(x=>x.State,"Stopping").SetProperty(x=>x.UpdatedUtc,stamp),ct)!=1)return Results.Conflict();
        var id=await Call(p,"StopEgress",new{egress_id=row.ProviderId},$"kian-{tenant:N}-{course:N}-{session:N}",row.ProviderId,ct);
        await query.Where(x=>x.Id==row.Id && x.State=="Stopping" && x.UpdatedUtc==stamp && x.TerminalEvidenceUtc==null).ExecuteUpdateAsync(s=>s.SetProperty(x=>x.State,id==null?"StopUncertain":"StopAccepted").SetProperty(x=>x.UpdatedUtc,DateTimeOffset.UtcNow),ct);
        return id is null?Results.StatusCode(502):Results.NoContent();
    }
    private static async Task<IResult> Read(Guid tenant,Guid course,Guid session,LearningDbContext db,TenantAccess access,ClaimsPrincipal user,HttpContext http,CancellationToken ct)
    {
        http.Response.Headers.CacheControl="private, no-store";
        if(await LearningEndpoints.Allowed(db,access,user,tenant,course,true,ct) is null)return Results.NotFound();
        var row=await Rows(db,tenant,course,session).AsNoTracking().SingleOrDefaultAsync(ct);
        return row is null?Results.NotFound():Results.Ok(new{row.Id,row.State,row.RequestedUtc,row.UpdatedUtc,row.TerminalEvidenceUtc,row.TerminalStatus,row.ReportedBytes,row.ImportRecordingId,row.ImportReservedUtc,row.AutomaticStopAttempts,row.NextStopCheckUtc,automaticStopExhausted=row.AutomaticStopAttempts>=12,requiresStartReconciliation=row.ProviderId==null && (string.Equals(row.State, "Starting", StringComparison.Ordinal) || string.Equals(row.State, "Uncertain", StringComparison.Ordinal)),providerCompletionReported=row.TerminalStatus==3,captureVerified=false,importReady=false});
    }
}
