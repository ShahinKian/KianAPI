#nullable enable
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;
namespace Kian.Learning.Business;
public static class LearningInteractiveEndpoints
{
    internal static void Map(RouteGroupBuilder g)
    {
        var room=g.MapGroup("/courses/{course:guid}/sessions/{session:guid}/interactive");
        room.MapPut("/policy",Policy);
        room.MapGet("/policy",ReadPolicy);
        room.MapPost("/join",Join);
        room.MapPut("/hand",Hand);
        room.MapGet("/participants",Participants);
    }
    private static async Task<IResult> ReadPolicy(Guid tenant, Guid course, Guid session, LearningDbContext db,
        ILearningAccess access, ClaimsPrincipal user, HttpContext http, CancellationToken ct)
    {
        http.Response.Headers.CacheControl = "private, no-store";
        if (await LearningCourseEndpoints.Allowed(db, access, user, tenant, course, true, ct) is not { Status: "Published" } ||
            !await db.ClassroomSessions.AnyAsync(x => x.TenantId == tenant && x.CourseId == course && x.Id == session && x.Mode != "Physical", ct))
            return Results.NotFound();
        var row = await Policies(db, tenant, course, session).AsNoTracking().SingleOrDefaultAsync(ct);
        return Results.Ok(new { configured = row is not null, enabled = row?.Enabled ?? false,
            studentPublish = row?.StudentPublish ?? false, rowVersion = row?.RowVersion });
    }

    private static IQueryable<ClassroomInteractivePolicy> Policies(LearningDbContext db,Guid tenant,Guid course,Guid session)=>
        db.ClassroomInteractivePolicies.Where(x=>x.TenantId==tenant && x.CourseId==course && x.SessionId==session);
    private static IQueryable<ClassroomParticipation> People(LearningDbContext db,Guid tenant,Guid course,Guid session)=>
        db.ClassroomParticipations.Where(x=>x.TenantId==tenant && x.CourseId==course && x.SessionId==session);
    public sealed record PolicyInput(bool Enabled,bool StudentPublish,byte[]? RowVersion);
    private static async Task<IResult> Policy(Guid tenant,Guid course,Guid session,PolicyInput input,LearningDbContext db,ILearningAccess access,ClaimsPrincipal user,CancellationToken ct)
    {
        if(await LearningCourseEndpoints.Allowed(db,access,user,tenant,course,true,ct) is not {Status:"Published"})return Results.NotFound();
        await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
        if(!await db.ClassroomSessions.AnyAsync(x=>x.TenantId==tenant && x.CourseId==course && x.Id==session && x.Status=="Scheduled" && x.Mode!="Physical" && x.StartsUtc>DateTimeOffset.UtcNow,ct))return Results.NotFound();
        var row=await Policies(db,tenant,course,session).SingleOrDefaultAsync(ct);
        if(row is null)
        {
            if(input.RowVersion is not null)return Results.Conflict();
            row=new(){TenantId=tenant,CourseId=course,SessionId=session};db.ClassroomInteractivePolicies.Add(row);
        }
        else if(!LearningCourseEndpoints.Version(row.RowVersion,input.RowVersion))return Results.Conflict();
        row.Enabled=input.Enabled;row.StudentPublish=input.StudentPublish;
        try{await db.SaveChangesAsync(ct);await tx.CommitAsync(ct);}catch(DbUpdateException){return Results.Conflict();}
        return Results.Ok(new{row.Enabled,row.StudentPublish,row.RowVersion});
    }
    public sealed record Grant(long Actor,bool Host,bool Publish,DateTimeOffset End);
    private static Task<Grant?> Allowed(Guid tenant,Guid course,Guid session,LearningDbContext db,ILearningAccess access,ClaimsPrincipal user,DateTimeOffset now,CancellationToken ct) =>
        AllowedAsync(tenant,course,session,db,access.CanAccessCenterAsync,user,now,ct);

    // The compatibility worker uses the same grant decision without a second implementation.
    public static async Task<Grant?> AllowedAsync(Guid tenant,Guid course,Guid session,LearningDbContext db,
        Func<ClaimsPrincipal,Guid,Guid,bool,CancellationToken,Task<bool>> canAccess,ClaimsPrincipal user,DateTimeOffset now,CancellationToken ct)
    {
        var actor=LearningActor.Id(user);
        if(actor<=0)return null;
        var parent=await db.Courses.AsNoTracking().SingleOrDefaultAsync(x=>x.TenantId==tenant && x.Id==course,ct);
        if(parent is not {Status:"Published"} || !await canAccess(user,tenant,parent.CenterId,false,ct))return null;
        var policy=await Policies(db,tenant,course,session).AsNoTracking().SingleOrDefaultAsync(x=>x.Enabled,ct);
        var row=await db.ClassroomSessions.AsNoTracking().SingleOrDefaultAsync(x=>x.TenantId==tenant && x.CourseId==course && x.Id==session && x.Status=="Scheduled" && x.Mode!="Physical" && x.StartsUtc<=now && x.EndsUtc>now,ct);
        if(policy is null || row is null)return null;
        if(await People(db,tenant,course,session).AnyAsync(x=>x.UserId==actor && x.RevokedUtc!=null,ct))return null;
        var host=await LearningPathEndpoints.ReviewerAsync(tenant,course,db,canAccess,user,true,ct);
        if(!host && (!await db.ClassroomSeats.AnyAsync(x=>x.TenantId==tenant && x.CourseId==course && x.SessionId==session && x.UserId==actor,ct) ||
            !await db.Enrollments.AnyAsync(x=>x.TenantId==tenant && x.CourseId==course && x.UserId==actor && x.RevokedUtc==null && x.StartsUtc<=now && x.EndsUtc>=row.EndsUtc,ct)))return null;
        return new(actor,host,host||policy.StudentPublish,row.EndsUtc);
    }
    private static string B64(byte[] bytes)=>Convert.ToBase64String(bytes).TrimEnd('=').Replace('+','-').Replace('/','_');
    internal static string Token(string key,string secret,string room,long actor,bool publish,bool host,DateTimeOffset now,DateTimeOffset end)
    {
        var header=B64(Encoding.UTF8.GetBytes("{\"alg\":\"HS256\",\"typ\":\"JWT\"}"));
        var sources=publish?new[]{"camera","microphone"}:Array.Empty<string>();
        if(host)sources=["camera","microphone","screen_share","screen_share_audio"];
        var payload=B64(JsonSerializer.SerializeToUtf8Bytes(new{iss=key,sub=actor.ToString(System.Globalization.CultureInfo.InvariantCulture),
            nbf=now.ToUnixTimeSeconds(),exp=end.ToUnixTimeSeconds(),video=new{roomJoin=true,room,canSubscribe=true,canPublish=publish,canPublishData=false,
            canPublishSources=sources}}));
        var body=header+"."+payload;
        return body+"."+B64(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret),Encoding.UTF8.GetBytes(body)));
    }
    private static async Task<IResult> Join(Guid tenant,Guid course,Guid session,LearningDbContext db,ILearningAccess access,ClaimsPrincipal user,HttpContext http,IConfiguration config,CancellationToken ct)
    {
        http.Response.Headers.CacheControl="private, no-store";
        if(!config.GetValue<bool>("Learning:Interactive:Enabled"))return Results.NotFound();
        var key=config["Learning:Interactive:ApiKey"];var secret=config["Learning:Interactive:ApiSecret"];var url=config["Learning:Interactive:Url"];
        if(string.IsNullOrWhiteSpace(key) || key.Length>128 || string.IsNullOrEmpty(secret) || Encoding.UTF8.GetByteCount(secret)<32 ||
            !Uri.TryCreate(url,UriKind.Absolute,out var endpoint) || !string.Equals(endpoint.Scheme, "wss", StringComparison.Ordinal) || !string.IsNullOrEmpty(endpoint.UserInfo) ||
            !string.IsNullOrEmpty(endpoint.Query) || !string.IsNullOrEmpty(endpoint.Fragment))return Results.StatusCode(503);
        await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
        var now=DateTimeOffset.UtcNow;var grant=await Allowed(tenant,course,session,db,access,user,now,ct);
        if(grant is null)return Results.NotFound();
        var end=now.AddSeconds(45);if(end>grant.End)end=grant.End;
        if(end.ToUnixTimeSeconds()<=now.ToUnixTimeSeconds())return Results.NotFound();
        var row=await People(db,tenant,course,session).SingleOrDefaultAsync(x=>x.UserId==grant.Actor,ct);
        if(row is null){row=new(){TenantId=tenant,CourseId=course,SessionId=session,UserId=grant.Actor,FirstGrantUtc=now};db.ClassroomParticipations.Add(row);}
        row.LastGrantUtc=now;row.IssuedHost=grant.Host;row.IssuedPublish=grant.Publish;row.RuntimeCheckUtc=now;
        var room=$"kian-{tenant:N}-{course:N}-{session:N}";
        var token=Token(key,secret,room,grant.Actor,grant.Publish,grant.Host,now,end);
        try{await db.SaveChangesAsync(ct);await tx.CommitAsync(ct);}catch(DbUpdateException){return Results.Conflict();}
        return Results.Ok(new{url=endpoint.AbsoluteUri,room,token,expiresUtc=end,role=grant.Host?"Host":"Student",canPublish=grant.Publish,
            canShareScreen=grant.Host,provider="LiveKit",connectionVerified=false});
    }
    public sealed record HandInput(bool Raised);
    private static async Task<IResult> Hand(Guid tenant,Guid course,Guid session,HandInput input,LearningDbContext db,ILearningAccess access,ClaimsPrincipal user,IConfiguration config,CancellationToken ct)
    {
        if(!config.GetValue<bool>("Learning:Interactive:Enabled"))return Results.NotFound();
        await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
        var grant=await Allowed(tenant,course,session,db,access,user,DateTimeOffset.UtcNow,ct);
        if(grant is null || grant.Host)return Results.NotFound();
        var changed=await People(db,tenant,course,session).Where(x=>x.UserId==grant.Actor).ExecuteUpdateAsync(s=>s.SetProperty(x=>x.HandRaised,input.Raised),ct);
        await tx.CommitAsync(ct);return changed==1?Results.NoContent():Results.NotFound();
    }
    private static async Task<IResult> Participants(Guid tenant,Guid course,Guid session,LearningDbContext db,ILearningAccess access,ClaimsPrincipal user,HttpContext http,CancellationToken ct,int page=1,int size=25)
    {
        http.Response.Headers.CacheControl="private, no-store";
        if(!await LearningPathEndpoints.Reviewer(tenant,course,db,access,user,false,ct) ||
            !await db.ClassroomSessions.AnyAsync(x=>x.TenantId==tenant && x.CourseId==course && x.Id==session,ct))return Results.NotFound();
        if(page is <1 or >1000 || size is <1 or >100)return Results.BadRequest();
        var rows=await People(db,tenant,course,session).AsNoTracking().OrderBy(x=>x.UserId).Skip((page-1)*size).Take(size)
            .Select(x=>new{x.UserId,x.FirstGrantUtc,x.LastGrantUtc,x.HandRaised,x.RevokedUtc}).ToListAsync(ct);
        return Results.Ok(new{items=rows,evidence="TokenIssued",connectionVerified=false});
    }
}
