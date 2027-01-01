#nullable enable
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Kian.InternetRadio.Api.Tenancy;
using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
namespace Kian.InternetRadio.Api.Platform;
internal static class ClassroomPresenceEndpoints
{
    private const int MaxBody=65536;
    internal static void MapWebhook(WebApplication app)=>
        app.MapPost("/api/v1/integrations/livekit/classroom/webhook",Receive).AllowAnonymous().RequireRateLimiting("tenant-api");
    internal static void Map(RouteGroupBuilder room)=>room.MapGet("/presence/{actor:long}",Report);
    private static bool Identifier(string? value)=>value is {Length:>0 and <=100} && value.All(ch=>char.IsAsciiLetterOrDigit(ch)||ch=='_'||ch=='-');
    private static bool Room(string? value,out Guid tenant,out Guid course,out Guid session)
    {
        tenant=course=session=Guid.Empty;
        var parts=value?.Split('-');
        return parts is {Length:4} && string.Equals(parts[0], "kian", StringComparison.Ordinal) && Guid.TryParseExact(parts[1],"N",out tenant) &&
            Guid.TryParseExact(parts[2],"N",out course) && Guid.TryParseExact(parts[3],"N",out session) &&
            string.Equals(value, $"kian-{tenant:N}-{course:N}-{session:N}", StringComparison.Ordinal);
    }
    private static async Task<bool> Authenticate(string token,byte[] body,string key,string secret)
    {
        if(token.Length>4096)return false;
        try
        {
            var handler=new JsonWebTokenHandler();
            var validation=await handler.ValidateTokenAsync(token,new TokenValidationParameters{
                ValidateIssuer=true,ValidIssuer=key,ValidateAudience=true,RequireAudience=false,
                // LiveKit webhook JWTs intentionally have no audience; reject tokens that add one.
                AudienceValidator=(audiences,_,_)=>audiences is null || !audiences.Any(),
                ValidateLifetime=true,RequireExpirationTime=true,
                RequireSignedTokens=true,ValidateIssuerSigningKey=true,IssuerSigningKey=new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secret)),
                ValidAlgorithms=new[]{SecurityAlgorithms.HmacSha256},ClockSkew=TimeSpan.FromSeconds(15)});
            if(!validation.IsValid || validation.SecurityToken is not JsonWebToken jwt ||
                !jwt.TryGetPayloadValue<string>("sha256",out var hash) || hash is null)return false;
            var expected=SHA256.HashData(body);
            var actual=Convert.FromBase64String(hash);
            return actual.Length==expected.Length && CryptographicOperations.FixedTimeEquals(actual,expected);
        }
        catch(Exception ex) when(ex is ArgumentException or FormatException or SecurityTokenException){return false;}
    }
    private static string? ReadString(JsonElement element,string name)=>element.TryGetProperty(name,out var v)&&v.ValueKind==JsonValueKind.String?v.GetString():null;
    private static async Task<IResult> Receive(HttpContext http,LearningDbContext db,IConfiguration config,CancellationToken ct)
    {
        http.Response.Headers.CacheControl="private, no-store";
        if(!config.GetValue<bool>("Learning:Interactive:WebhookEnabled"))return Results.NotFound();
        var key=config["Learning:Interactive:ApiKey"];var secret=config["Learning:Interactive:ApiSecret"];
        if(string.IsNullOrWhiteSpace(key) || key.Length>128 || string.IsNullOrEmpty(secret) || Encoding.UTF8.GetByteCount(secret)<32)return Results.StatusCode(503);
        if(http.Request.ContentLength>MaxBody)return Results.StatusCode(413);
        var auth=http.Request.Headers.Authorization.ToString();
        // LiveKit sends the signed JWT in Authorization; accept raw or Bearer form.
        var token=auth.StartsWith("Bearer ",StringComparison.OrdinalIgnoreCase)?auth[7..]:auth;
        if(string.IsNullOrEmpty(token)||token.Length>4096)return Results.Unauthorized();
        using var buffer=new MemoryStream();var chunk=new byte[4096];
        int n;
        while((n=await http.Request.Body.ReadAsync(chunk.AsMemory(),ct))!=0)
        {
            if(buffer.Length+n>MaxBody)return Results.StatusCode(413);
            await buffer.WriteAsync(chunk.AsMemory(0,n),ct);
        }
        var body=buffer.ToArray();
        if(!await Authenticate(token,body,key,secret))return Results.Unauthorized();
        try
        {
            using var json=JsonDocument.Parse(body,new JsonDocumentOptions{MaxDepth=16});
            return await ProcessEventAsync(json.RootElement,db,config,ct);
        }
        catch(JsonException){return Results.BadRequest();}
    }
    private static async Task<IResult> ProcessEventAsync(JsonElement root,LearningDbContext db,IConfiguration config,CancellationToken ct)
    {
        if(root.ValueKind!=JsonValueKind.Object)return Results.BadRequest();
        var type=ReadString(root,"event");
        if(string.Equals(type, "egress_ended", StringComparison.Ordinal) && config.GetValue<bool>("Learning:Interactive:CaptureEvidenceEnabled"))return await ClassroomCaptureEvidence.Receive(root,db,ct,config.GetValue<bool>("Learning:Interactive:CaptureUnknownRecoveryEnabled"));
        if(type is not ("participant_joined" or "participant_left"))return Results.NoContent();
        var id=ReadString(root,"id");
        if(!Identifier(id) || !root.TryGetProperty("room",out var r) || r.ValueKind!=JsonValueKind.Object ||
            !Room(ReadString(r,"name"),out var tenant,out var course,out var session) ||
            !root.TryGetProperty("participant",out var p) || p.ValueKind!=JsonValueKind.Object ||
            !long.TryParse(ReadString(p,"identity"),System.Globalization.NumberStyles.None,System.Globalization.CultureInfo.InvariantCulture,out var actor) || actor<=0 ||
            !Identifier(ReadString(p,"sid")) || !root.TryGetProperty("createdAt",out var time))return Results.BadRequest();
        long seconds;
        if(time.ValueKind==JsonValueKind.String){if(!long.TryParse(time.GetString(), System.Globalization.CultureInfo.InvariantCulture,out seconds))return Results.BadRequest();}
        else if(time.ValueKind!=JsonValueKind.Number || !time.TryGetInt64(out seconds))return Results.BadRequest();
        if(seconds<0 || seconds>253402300799L)return Results.BadRequest();
        var occurred=DateTimeOffset.FromUnixTimeSeconds(seconds);var now=DateTimeOffset.UtcNow;
        if(occurred>now.AddSeconds(15)||occurred<now.AddDays(-1))return Results.BadRequest();
        var kind=string.Equals(type, "participant_joined", StringComparison.Ordinal)?"Joined":"Left";var sid=ReadString(p,"sid")!;
        return await PersistPresenceAsync(db,tenant,course,session,actor,id!,kind,sid,occurred,now,ct);
    }

    private static async Task<IResult> PersistPresenceAsync(LearningDbContext db,Guid tenant,Guid course,Guid session,long actor,string id,string kind,string sid,DateTimeOffset occurred,DateTimeOffset now,CancellationToken ct)
    {
        await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
        var existing=await db.ClassroomPresenceEvents.AsNoTracking().SingleOrDefaultAsync(x=>x.TenantId==tenant && x.CourseId==course && x.SessionId==session && x.EventId==id,ct);
        if(existing is not null)return existing.UserId==actor && string.Equals(existing.ParticipantSid, sid, StringComparison.Ordinal) && string.Equals(existing.Kind, kind, StringComparison.Ordinal) && existing.OccurredUtc==occurred?Results.NoContent():Results.Conflict();
        var participation=await db.ClassroomParticipations.AsNoTracking().SingleOrDefaultAsync(x=>x.TenantId==tenant && x.CourseId==course && x.SessionId==session && x.UserId==actor,ct);
        var scheduled=await db.ClassroomSessions.AsNoTracking().SingleOrDefaultAsync(x=>x.TenantId==tenant && x.CourseId==course && x.Id==session,ct);
        if(participation is null || scheduled is null || occurred<participation.FirstGrantUtc.AddSeconds(-1) ||
            occurred<scheduled.StartsUtc.AddSeconds(-1) || occurred>scheduled.EndsUtc.AddDays(1))return Results.NoContent();
        if(await db.ClassroomPresenceEvents.CountAsync(x=>x.TenantId==tenant && x.CourseId==course && x.SessionId==session && x.UserId==actor,ct)>=512)return Results.StatusCode(429);
        db.ClassroomPresenceEvents.Add(new(){TenantId=tenant,CourseId=course,SessionId=session,UserId=actor,EventId=id,ParticipantSid=sid,Kind=kind,OccurredUtc=occurred,ReceivedUtc=now});
        try{await db.SaveChangesAsync(ct);await tx.CommitAsync(ct);}catch(DbUpdateException){return Results.Conflict();}
        return Results.NoContent();
    }

    // Count only paired provider events, clipped to schedule, merging overlapping connections.
    internal static long Duration(IEnumerable<ClassroomPresenceEvent> events,DateTimeOffset start,DateTimeOffset end)
    {
        var ranges=new List<(DateTimeOffset Start,DateTimeOffset End)>();
        foreach(var group in events.GroupBy(x=>x.ParticipantSid,StringComparer.Ordinal))
        {
            DateTimeOffset? joined=null;
            foreach(var e in group.OrderBy(x=>x.OccurredUtc).ThenBy(x=>string.Equals(x.Kind, "Joined", StringComparison.Ordinal)?0:1))
            {
                if(string.Equals(e.Kind, "Joined", StringComparison.Ordinal)){joined??=e.OccurredUtc;continue;}
                if(joined is not DateTimeOffset j)continue;
                var a=j>start?j:start;var b=e.OccurredUtc<end?e.OccurredUtc:end;
                if(b>a)ranges.Add((a,b));
                joined=null;
            }
        }
        long ticks=0;DateTimeOffset? left=null;DateTimeOffset right=default;
        foreach(var range in ranges.OrderBy(x=>x.Start))
        {
            if(left is null){left=range.Start;right=range.End;}
            else if(range.Start<=right){if(range.End>right)right=range.End;}
            else{ticks+=(right-left.Value).Ticks;left=range.Start;right=range.End;}
        }
        if(left.HasValue)ticks+=(right-left.Value).Ticks;
        return ticks/TimeSpan.TicksPerSecond;
    }
    private static async Task<IResult> Report(Guid tenant,Guid course,Guid session,long actor,LearningDbContext db,TenantAccess access,ClaimsPrincipal user,HttpContext http,CancellationToken ct)
    {
        http.Response.Headers.CacheControl="private, no-store";
        if(!await LearningPaths.Reviewer(tenant,course,db,access,user,false,ct))return Results.NotFound();
        var row=await db.ClassroomSessions.AsNoTracking().SingleOrDefaultAsync(x=>x.TenantId==tenant && x.CourseId==course && x.Id==session,ct);
        if(row is null || !await db.ClassroomParticipations.AnyAsync(x=>x.TenantId==tenant && x.CourseId==course && x.SessionId==session && x.UserId==actor,ct))return Results.NotFound();
        var events=await db.ClassroomPresenceEvents.AsNoTracking().Where(x=>x.TenantId==tenant && x.CourseId==course && x.SessionId==session && x.UserId==actor)
            .OrderBy(x=>x.OccurredUtc).Take(512).ToListAsync(ct);
        return Results.Ok(new{userId=actor,eventCount=events.Count,pairedPresenceSeconds=Duration(events,row.StartsUtc,row.EndsUtc),
            evidence="SignedProviderEvents",attendanceVerified=false,complete=false});
    }
}
