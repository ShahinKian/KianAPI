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
// Explicit operator actions only; not an autonomous runtime controller.
internal static class ClassroomRuntimeEndpoints
{
    internal static void Map(RouteGroupBuilder room)
    {
        room.MapPost("/runtime/close",Close);
        room.MapPost("/runtime/participants/{actor:long}/remove",Remove);
        room.MapPost("/runtime/participants/{actor:long}/revoke",Revoke);
    }
    private static string B64(byte[] bytes)=>Convert.ToBase64String(bytes).TrimEnd('=').Replace('+','-').Replace('/','_');
    internal static string AdminToken(string key,string secret,string room,DateTimeOffset now)
    {
        var header=B64(Encoding.UTF8.GetBytes("{\"alg\":\"HS256\",\"typ\":\"JWT\"}"));
        var payload=B64(JsonSerializer.SerializeToUtf8Bytes(new{iss=key,nbf=now.ToUnixTimeSeconds(),exp=now.AddSeconds(30).ToUnixTimeSeconds(),
            video=new{room,roomAdmin=true,roomCreate=true}}));
        var body=header+"."+payload;
        return body+"."+B64(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret),Encoding.UTF8.GetBytes(body)));
    }
    private static async Task<IResult> Invoke(Guid tenant,Guid course,Guid session,long? actor,LearningDbContext db,TenantAccess access,ClaimsPrincipal user,HttpContext http,IConfiguration config,CancellationToken ct)
    {
        http.Response.Headers.CacheControl="private, no-store";
        if(!config.GetValue<bool>("Learning:Interactive:RuntimeEnabled") || !config.GetValue<bool>("Learning:Interactive:Enabled"))return Results.NotFound();
        if(await LearningEndpoints.Allowed(db,access,user,tenant,course,true,ct) is null)return Results.NotFound();
        if(!await db.ClassroomInteractivePolicies.AnyAsync(x=>x.TenantId==tenant && x.CourseId==course && x.SessionId==session,ct))return Results.NotFound();
        if(actor.HasValue && (actor<=0 || !await db.ClassroomParticipations.AnyAsync(x=>x.TenantId==tenant && x.CourseId==course && x.SessionId==session && x.UserId==actor,ct)))return Results.NotFound();
        var key=config["Learning:Interactive:ApiKey"];var secret=config["Learning:Interactive:ApiSecret"];
        if(string.IsNullOrWhiteSpace(key) || key.Length>128 || string.IsNullOrEmpty(secret) || Encoding.UTF8.GetByteCount(secret)<32 ||
            !Uri.TryCreate(config["Learning:Interactive:AdminUrl"],UriKind.Absolute,out var endpoint) || !string.Equals(endpoint.Scheme, "https", StringComparison.Ordinal) ||
            !string.Equals(endpoint.AbsolutePath, "/", StringComparison.Ordinal) || endpoint.UserInfo.Length!=0 || endpoint.Query.Length!=0 || endpoint.Fragment.Length!=0)return Results.StatusCode(503);
        var factory=http.RequestServices.GetService<IHttpClientFactory>();if(factory is null)return Results.StatusCode(503);
        var room=$"kian-{tenant:N}-{course:N}-{session:N}";
        // Close first prevents future application grants even if external deletion fails.
        if(!actor.HasValue)
        {
            await db.ClassroomInteractivePolicies.Where(x=>x.TenantId==tenant && x.CourseId==course && x.SessionId==session)
                .ExecuteUpdateAsync(s=>s.SetProperty(x=>x.Enabled,false),ct);
        }
        var method=actor.HasValue?"RemoveParticipant":"DeleteRoom";
        using var request=new HttpRequestMessage(HttpMethod.Post,new Uri(endpoint,"/twirp/livekit.RoomService/"+method));
        request.Headers.Authorization=new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer",AdminToken(key,secret,room,DateTimeOffset.UtcNow));
        request.Content=actor.HasValue?JsonContent.Create(new{room,identity=actor.Value.ToString(System.Globalization.CultureInfo.InvariantCulture)}):JsonContent.Create(new{room});
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);timeout.CancelAfter(TimeSpan.FromSeconds(5));
        try
        {
            using var client=factory.CreateClient("classroom-runtime");
            using var response=await client.SendAsync(request,HttpCompletionOption.ResponseHeadersRead,timeout.Token);
            if(!response.IsSuccessStatusCode)return Results.StatusCode(502);
            return Results.Ok(new{providerAccepted=true,roomClosed = !actor.HasValue,automaticRevocation=false,existingTokenReplayPossible=true});
        }
        catch(HttpRequestException){return Results.StatusCode(502);}
        catch(OperationCanceledException) when(!ct.IsCancellationRequested){return Results.StatusCode(504);}
    }
    private static async Task<IResult> Revoke(Guid tenant,Guid course,Guid session,long actor,LearningDbContext db,TenantAccess access,ClaimsPrincipal user,HttpContext http,CancellationToken ct)
    {
        http.Response.Headers.CacheControl="private, no-store";
        if(actor<=0 || actor==AudienceEntitlement.Actor(user) || await LearningEndpoints.Allowed(db,access,user,tenant,course,true,ct) is null)return Results.NotFound();
        var now=DateTimeOffset.UtcNow;
        var count=await db.ClassroomParticipations.Where(x=>x.TenantId==tenant && x.CourseId==course && x.SessionId==session && x.UserId==actor)
            .ExecuteUpdateAsync(s=>s.SetProperty(x=>x.RevokedUtc,x=>x.RevokedUtc??now).SetProperty(x=>x.RuntimeCheckUtc,(DateTimeOffset?)now).SetProperty(x=>x.HandRaised,false),ct);
        return count==0?Results.NotFound():Results.NoContent();
    }
    private static Task<IResult> Close(Guid tenant,Guid course,Guid session,LearningDbContext db,TenantAccess access,ClaimsPrincipal user,HttpContext http,IConfiguration config,CancellationToken ct)
        =>Invoke(tenant,course,session,null,db,access,user,http,config,ct);
    private static Task<IResult> Remove(Guid tenant,Guid course,Guid session,long actor,LearningDbContext db,TenantAccess access,ClaimsPrincipal user,HttpContext http,IConfiguration config,CancellationToken ct)
        =>Invoke(tenant,course,session,actor,db,access,user,http,config,ct);
}
