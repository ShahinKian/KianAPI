#nullable enable
using System.Security.Claims;
using Kian.InternetRadio.Api.Tenancy;
using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;
namespace Kian.InternetRadio.Api.Platform;
internal static class ClassroomLiveEndpoints
{
    internal static void Map(RouteGroupBuilder g)
    {
        g.MapPut("/courses/{course:guid}/sessions/{session:guid}/live/{channel:guid}",Link);
        g.MapGet("/courses/{course:guid}/sessions/{session:guid}/live",Join);
    }
    // Private channels are created private from inception, never converted from public channels.
    private static async Task<IResult> Link(Guid tenant,Guid course,Guid session,Guid channel,LearningDbContext db,TenantAccess access,ClaimsPrincipal user,HttpContext http,CancellationToken ct)
    {
        var parent=await LearningEndpoints.Allowed(db,access,user,tenant,course,true,ct);
        var streaming=http.RequestServices.GetService<StreamingDbContext>();
        if(parent is not {Status:"Published"} || streaming is null)return Results.NotFound();
        if(!await streaming.LiveChannelRows.AnyAsync(x=>x.TenantId==tenant && x.Id==channel && x.CenterId==parent.CenterId && x.ClassroomOnly && x.Enabled && !x.AllowAds && !x.RecordingEnabled && !x.CatchupEnabled,ct))return Results.NotFound();
        await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
        if(!await db.ClassroomSessions.AnyAsync(x=>x.TenantId==tenant && x.CourseId==course && x.Id==session && x.Status=="Scheduled" && x.Mode!="Physical" && x.StartsUtc>DateTimeOffset.UtcNow,ct))return Results.NotFound();
        var existing=await db.ClassroomLiveLinks.AsNoTracking().SingleOrDefaultAsync(x=>x.TenantId==tenant && x.CourseId==course && x.SessionId==session,ct);
        if(existing is not null)return existing.ChannelId==channel?Results.NoContent():Results.Conflict();
        if(await db.ClassroomLiveLinks.AnyAsync(x=>x.TenantId==tenant && x.ChannelId==channel,ct))return Results.Conflict();
        db.ClassroomLiveLinks.Add(new(){TenantId=tenant,CourseId=course,SessionId=session,ChannelId=channel});
        try{await db.SaveChangesAsync(ct);await tx.CommitAsync(ct);}catch(DbUpdateException){return Results.Conflict();}
        return Results.NoContent();
    }
    internal static async Task<DateTimeOffset?> UntilAsync(LiveChannel channel,ClaimsPrincipal user,HttpContext http,DateTimeOffset now,CancellationToken ct)
    {
        if(!channel.ClassroomOnly)return DateTimeOffset.MaxValue;
        if(!channel.Enabled || channel.AllowAds || channel.RecordingEnabled || channel.CatchupEnabled)return null;
        var db=http.RequestServices.GetService<LearningDbContext>();
        if(db is null)return null;
        var actor=AudienceEntitlement.Actor(user);if(actor<=0)return null;
        var tenant=channel.TenantId;
        // A single scoped SQL query; no fallback to general center membership.
        return await (from link in db.ClassroomLiveLinks.AsNoTracking()
            join s in db.ClassroomSessions.AsNoTracking() on new{link.TenantId,link.CourseId,Id=link.SessionId} equals new{s.TenantId,s.CourseId,s.Id}
            join course in db.Courses.AsNoTracking() on new{s.TenantId,Id=s.CourseId} equals new{course.TenantId,course.Id}
            where link.TenantId==tenant && link.ChannelId==channel.Id && course.CenterId==channel.CenterId && course.Status=="Published" &&
            s.Status=="Scheduled" && s.Mode!="Physical" && s.StartsUtc<=now && s.EndsUtc>now &&
            db.ClassroomSeats.Any(seat=>seat.TenantId==tenant && seat.CourseId==s.CourseId && seat.SessionId==s.Id && seat.UserId==actor) &&
            db.Enrollments.Any(e=>e.TenantId==tenant && e.CourseId==s.CourseId && e.UserId==actor && e.RevokedUtc==null && e.StartsUtc<=now && e.EndsUtc>=s.EndsUtc)
            select (DateTimeOffset?)s.EndsUtc).SingleOrDefaultAsync(ct);
    }
    private static async Task<IResult> Join(Guid tenant,Guid course,Guid session,LearningDbContext db,TenantAccess access,ClaimsPrincipal user,HttpContext http,CancellationToken ct)
    {
        http.Response.Headers.CacheControl="private, no-store";
        if(await LearningEndpoints.Allowed(db,access,user,tenant,course,false,ct) is not {Status:"Published"})return Results.NotFound();
        var streaming=http.RequestServices.GetService<StreamingDbContext>();if(streaming is null)return Results.NotFound();
        var link=await db.ClassroomLiveLinks.AsNoTracking().SingleOrDefaultAsync(x=>x.TenantId==tenant && x.CourseId==course && x.SessionId==session,ct);
        if(link is null)return Results.NotFound();
        var channel=await streaming.LiveChannelRows.AsNoTracking().SingleOrDefaultAsync(x=>x.TenantId==tenant && x.Id==link.ChannelId && x.ClassroomOnly,ct);
        if(channel is null || await UntilAsync(channel,user,http,DateTimeOffset.UtcNow,ct) is not DateTimeOffset end)return Results.NotFound();
        return Results.Ok(new{channelId=channel.Id,expiresUtc=end,audiencePath=$"/api/v1/tenants/{tenant:D}/streaming/channels/{channel.Id:D}/audience/sessions",interactive=false});
    }
}
