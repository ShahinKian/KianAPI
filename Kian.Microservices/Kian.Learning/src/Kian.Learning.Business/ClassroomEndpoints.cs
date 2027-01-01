#nullable enable
using System.Security.Claims;
using Kian.Core.Globalization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;
namespace Kian.Learning.Business;
internal static class ClassroomEndpoints
{
    internal static void Map(RouteGroupBuilder g)
    {
        g.MapPost("/courses/{course:guid}/sessions",Create);
        g.MapGet("/courses/{course:guid}/sessions",List);
        g.MapPut("/courses/{course:guid}/sessions/{session:guid}/seat",Reserve);
        g.MapDelete("/courses/{course:guid}/sessions/{session:guid}/seat",Release);
        g.MapPut("/courses/{course:guid}/sessions/{session:guid}/status",UpdateStatus);
        g.MapPut("/courses/{course:guid}/sessions/{session:guid}/attendance/{actor:long}",Attendance);
        g.MapGet("/courses/{course:guid}/sessions/{session:guid}/attendance",Roster);
    }
    private static IQueryable<ClassroomSession> Sessions(LearningDbContext db,Guid tenant,Guid course)=>
        db.ClassroomSessions.Where(x=>x.TenantId==tenant && x.CourseId==course);
    private static IQueryable<ClassroomSeat> Seats(LearningDbContext db,Guid tenant,Guid course,Guid session)=>
        db.ClassroomSeats.Where(x=>x.TenantId==tenant && x.CourseId==course && x.SessionId==session);
    private static Task<bool> Enrolled(LearningDbContext db,Guid tenant,Guid course,long actor,DateTimeOffset now,DateTimeOffset until,CancellationToken ct)=>
        db.Enrollments.AnyAsync(x=>x.TenantId==tenant && x.CourseId==course && x.UserId==actor && x.RevokedUtc==null && x.StartsUtc<=now && x.EndsUtc>=until && x.EndsUtc>now,ct);
    public sealed record SessionInput(string Title,string Culture,string Mode,string? Venue,DateTimeOffset StartsUtc,DateTimeOffset EndsUtc,int Capacity);
    private static async Task<IResult> Create(Guid tenant,Guid course,SessionInput input,LearningDbContext db,ILearningAccess access,ClaimsPrincipal user,CancellationToken ct)
    {
        if(await LearningCourseEndpoints.Allowed(db,access,user,tenant,course,true,ct) is not {Status:"Published"})return Results.NotFound();
        var culture=LocalePolicy.CanonicalCulture(input.Culture);var now=DateTimeOffset.UtcNow;
        if(!LearningCourseEndpoints.ValidTitle(input.Title) || culture is null || culture.Length>32 ||
            input.Mode is not ("Online" or "Physical" or "Hybrid") ||
            (string.Equals(input.Mode, "Online", StringComparison.Ordinal)?input.Venue is not null:string.IsNullOrWhiteSpace(input.Venue)||input.Venue.Length>500) ||
            input.Capacity is <1 or >1000 || input.StartsUtc<=now || input.StartsUtc>now.AddYears(1) ||
            input.EndsUtc<=input.StartsUtc || input.EndsUtc-input.StartsUtc>TimeSpan.FromHours(12))return Results.BadRequest();
        await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
        if(!await db.Courses.AnyAsync(x=>x.TenantId==tenant && x.Id==course && x.Status=="Published",ct))return Results.NotFound();
        if(await Sessions(db,tenant,course).CountAsync(x=>x.Status=="Scheduled",ct)>=365 ||
            await Sessions(db,tenant,course).AnyAsync(x=>x.Status=="Scheduled" && x.StartsUtc<input.EndsUtc && x.EndsUtc>input.StartsUtc,ct))return Results.Conflict();
        var row=new ClassroomSession{TenantId=tenant,CourseId=course,Title=input.Title.Trim(),Culture=culture,Mode=input.Mode,Venue=input.Venue?.Trim(),
            StartsUtc=input.StartsUtc.ToUniversalTime(),EndsUtc=input.EndsUtc.ToUniversalTime(),Capacity=input.Capacity};
        db.ClassroomSessions.Add(row);
        try{await db.SaveChangesAsync(ct);await tx.CommitAsync(ct);}catch(DbUpdateException){return Results.Conflict();}
        return Results.Ok(new{row.Id,row.RowVersion});
    }
    private static async Task<IResult> List(Guid tenant,Guid course,LearningDbContext db,ILearningAccess access,ClaimsPrincipal user,HttpContext http,CancellationToken ct,int page=1,int size=25)
    {
        http.Response.Headers.CacheControl="private, no-store";
        if(await LearningCourseEndpoints.Allowed(db,access,user,tenant,course,false,ct) is not {Status:"Published"})return Results.NotFound();
        if(page is <1 or >1000 || size is <1 or >100)return Results.BadRequest();
        var actor=LearningActor.Id(user);var now=DateTimeOffset.UtcNow;
        var reviewer=await LearningPathEndpoints.Reviewer(tenant,course,db,access,user,false,ct);
        if(!reviewer && !await Enrolled(db,tenant,course,actor,now,now,ct))return Results.NotFound();
        return Results.Ok(await Sessions(db,tenant,course).AsNoTracking().OrderBy(x=>x.StartsUtc).ThenBy(x=>x.Id)
            .Skip((page-1)*size).Take(size).Select(x=>new{x.Id,x.Title,x.Culture,x.Mode,x.StartsUtc,x.EndsUtc,x.Capacity,x.Status,x.RowVersion,
            reserved=db.ClassroomSeats.Any(s=>s.TenantId==tenant && s.CourseId==course && s.SessionId==x.Id && s.UserId==actor),
            venue=reviewer || (x.Status=="Scheduled" && db.ClassroomSeats.Any(s=>s.TenantId==tenant && s.CourseId==course && s.SessionId==x.Id && s.UserId==actor))?x.Venue:null}).ToListAsync(ct));
    }
    private static async Task<IResult> Reserve(Guid tenant,Guid course,Guid session,LearningDbContext db,ILearningAccess access,ClaimsPrincipal user,CancellationToken ct)
    {
        var actor=LearningActor.Id(user);
        if(actor<=0 || await LearningCourseEndpoints.Allowed(db,access,user,tenant,course,false,ct) is not {Status:"Published"})return Results.NotFound();
        await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
        var row=await Sessions(db,tenant,course).SingleOrDefaultAsync(x=>x.Id==session,ct);var now=DateTimeOffset.UtcNow;
        if(row is null || !string.Equals(row.Status, "Scheduled", StringComparison.Ordinal) || row.StartsUtc<=now || !await Enrolled(db,tenant,course,actor,now,row.EndsUtc,ct) ||
            !await db.Courses.AnyAsync(x=>x.TenantId==tenant && x.Id==course && x.Status=="Published",ct))return Results.NotFound();
        var seats=Seats(db,tenant,course,session);
        if(await seats.AnyAsync(x=>x.UserId==actor,ct))return Results.NoContent();
        if(await seats.CountAsync(ct)>=row.Capacity)return Results.Conflict("Classroom capacity reached.");
        db.ClassroomSeats.Add(new(){TenantId=tenant,CourseId=course,SessionId=session,UserId=actor,ReservedUtc=now});
        try{await db.SaveChangesAsync(ct);await tx.CommitAsync(ct);}catch(DbUpdateException){return Results.Conflict();}
        return Results.NoContent();
    }
    private static async Task<IResult> Release(Guid tenant,Guid course,Guid session,LearningDbContext db,ILearningAccess access,ClaimsPrincipal user,CancellationToken ct)
    {
        var actor=LearningActor.Id(user);
        if(actor<=0 || await LearningCourseEndpoints.Allowed(db,access,user,tenant,course,false,ct) is null)return Results.NotFound();
        await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
        if(!await Sessions(db,tenant,course).AnyAsync(x=>x.Id==session && x.Status=="Scheduled" && x.StartsUtc>DateTimeOffset.UtcNow,ct))return Results.Conflict();
        var count=await Seats(db,tenant,course,session).Where(x=>x.UserId==actor).ExecuteDeleteAsync(ct);
        await tx.CommitAsync(ct);return count==1?Results.NoContent():Results.NotFound();
    }
    public sealed record StatusInput(string Status,byte[]? RowVersion);
    private static async Task<IResult> UpdateStatus(Guid tenant,Guid course,Guid session,StatusInput input,LearningDbContext db,ILearningAccess access,ClaimsPrincipal user,CancellationToken ct)
    {
        if(await LearningCourseEndpoints.Allowed(db,access,user,tenant,course,true,ct) is null)return Results.NotFound();
        var row=await Sessions(db,tenant,course).SingleOrDefaultAsync(x=>x.Id==session,ct);
        if(row is null)return Results.NotFound();
        if(!string.Equals(row.Status, "Scheduled", StringComparison.Ordinal) || !LearningCourseEndpoints.Version(row.RowVersion,input.RowVersion) ||
            !(string.Equals(input.Status, "Cancelled", StringComparison.Ordinal) && row.StartsUtc>DateTimeOffset.UtcNow || string.Equals(input.Status, "Completed", StringComparison.Ordinal) && row.EndsUtc<=DateTimeOffset.UtcNow))return Results.Conflict();
        row.Status=input.Status;
        try{await db.SaveChangesAsync(ct);}catch(DbUpdateException){return Results.Conflict();}
        return Results.Ok(new{row.Status,row.RowVersion});
    }
    public sealed record AttendanceInput(bool Present,byte[]? RowVersion);
    private static async Task<IResult> Attendance(Guid tenant,Guid course,Guid session,long actor,AttendanceInput input,LearningDbContext db,ILearningAccess access,ClaimsPrincipal user,CancellationToken ct)
    {
        var reviewer=LearningActor.Id(user);
        if(reviewer<=0 || reviewer==actor || !await LearningPathEndpoints.Reviewer(tenant,course,db,access,user,true,ct))return Results.NotFound();
        await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
        if(!await LearningPathEndpoints.Reviewer(tenant,course,db,access,user,true,ct))return Results.NotFound();
        var now=DateTimeOffset.UtcNow;
        if(!await Sessions(db,tenant,course).AnyAsync(x=>x.Id==session && x.Status!="Cancelled" && x.StartsUtc<=now && x.EndsUtc>=now.AddDays(-30),ct) ||
            !await Seats(db,tenant,course,session).AnyAsync(x=>x.UserId==actor,ct))return Results.NotFound();
        var row=await db.ClassroomAttendance.SingleOrDefaultAsync(x=>x.TenantId==tenant && x.CourseId==course && x.SessionId==session && x.UserId==actor,ct);
        if(row is null)
        {
            if(input.RowVersion is not null)return Results.Conflict();
            row=new(){TenantId=tenant,CourseId=course,SessionId=session,UserId=actor};db.ClassroomAttendance.Add(row);
        }
        else if(!LearningCourseEndpoints.Version(row.RowVersion,input.RowVersion))return Results.Conflict();
        row.Present=input.Present;row.RecordedBy=reviewer;row.RecordedUtc=now;
        try{await db.SaveChangesAsync(ct);await tx.CommitAsync(ct);}catch(DbUpdateException){return Results.Conflict();}
        return Results.Ok(new{row.UserId,row.Present,row.RowVersion});
    }
    private static async Task<IResult> Roster(Guid tenant,Guid course,Guid session,LearningDbContext db,ILearningAccess access,ClaimsPrincipal user,HttpContext http,CancellationToken ct,int page=1,int size=25)
    {
        http.Response.Headers.CacheControl="private, no-store";
        if(!await LearningPathEndpoints.Reviewer(tenant,course,db,access,user,false,ct) ||
            !await Sessions(db,tenant,course).AnyAsync(x=>x.Id==session,ct))return Results.NotFound();
        if(page is <1 or >1000 || size is <1 or >100)return Results.BadRequest();
        // FirstOrDefault is translated inside EF's SQL expression tree; only ToListAsync executes I/O.
#pragma warning disable AsyncFixer02
        return Results.Ok(await Seats(db,tenant,course,session).AsNoTracking().OrderBy(x=>x.UserId).Skip((page-1)*size).Take(size)
            .Select(x=>new{x.UserId,x.ReservedUtc,present=db.ClassroomAttendance.Where(a=>a.TenantId==tenant && a.CourseId==course && a.SessionId==session && a.UserId==x.UserId).Select(a=>(bool?)a.Present).FirstOrDefault(),
            rowVersion=db.ClassroomAttendance.Where(a=>a.TenantId==tenant && a.CourseId==course && a.SessionId==session && a.UserId==x.UserId).Select(a=>a.RowVersion).FirstOrDefault()}).ToListAsync(ct));
#pragma warning restore AsyncFixer02
    }
}
