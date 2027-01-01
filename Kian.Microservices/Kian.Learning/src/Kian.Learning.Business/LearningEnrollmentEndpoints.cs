#nullable enable
using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;
namespace Kian.Learning.Business;
public static class LearningEnrollmentEndpoints
{
    public static void Map(RouteGroupBuilder g)
    {
        g.MapPut("/courses/{course:guid}/enrollments/{actor:long}",Enroll);
        g.MapDelete("/courses/{course:guid}/enrollments/{actor:long}",Revoke);
        g.MapGet("/courses/{course:guid}/progress",Read);
    }
    public sealed record EnrollmentInput(DateTimeOffset StartsUtc,DateTimeOffset EndsUtc,byte[]? RowVersion);
    private static async Task<IResult> Enroll(Guid tenant,Guid course,long actor,EnrollmentInput input,LearningDbContext db,ILearningAccess access,ClaimsPrincipal user,CancellationToken ct)
    {
        if(await LearningCourseEndpoints.Allowed(db,access,user,tenant,course,true,ct) is not {Status:"Published"})return Results.NotFound();
        if(actor<=0 || input.EndsUtc<=DateTimeOffset.UtcNow || input.EndsUtc<=input.StartsUtc || input.EndsUtc-input.StartsUtc>TimeSpan.FromDays(366))return Results.BadRequest();
        if(!await access.IsTenantMemberAsync(user,tenant,actor,ct))return Results.NotFound();
        await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
        if(!await db.Courses.AnyAsync(x=>x.TenantId==tenant && x.Id==course && x.Status=="Published",ct))return Results.NotFound();
        if(await db.Prerequisites.AnyAsync(x=>x.TenantId==tenant && x.CourseId==course && !db.Completions.Any(v=>v.TenantId==tenant && v.CourseId==x.RequiredCourseId && v.UserId==actor && v.RevokedUtc==null),ct))return Results.Conflict("Prerequisite completion required.");
        var row=await db.Enrollments.SingleOrDefaultAsync(x=>x.TenantId==tenant && x.CourseId==course && x.UserId==actor,ct);
        if(row is null)
        {
            if(input.RowVersion is not null)return Results.Conflict();
            row=new(){TenantId=tenant,CourseId=course,UserId=actor};db.Enrollments.Add(row);
        }
        else if(!LearningCourseEndpoints.Version(row.RowVersion,input.RowVersion))return Results.Conflict();
        row.StartsUtc=input.StartsUtc;row.EndsUtc=input.EndsUtc;row.RevokedUtc=null;
        try{await db.SaveChangesAsync(ct);await tx.CommitAsync(ct);}catch(DbUpdateException){return Results.Conflict();}
        return Results.Ok(new{row.UserId,row.RowVersion,row.StartsUtc,row.EndsUtc});
    }
    private static async Task<IResult> Revoke(Guid tenant,Guid course,long actor,LearningDbContext db,ILearningAccess access,ClaimsPrincipal user,CancellationToken ct)
    {
        if(await LearningCourseEndpoints.Allowed(db,access,user,tenant,course,true,ct) is null)return Results.NotFound();
        var now=DateTimeOffset.UtcNow;
        return await db.Enrollments.Where(x=>x.TenantId==tenant && x.CourseId==course && x.UserId==actor && x.RevokedUtc==null)
            .ExecuteUpdateAsync(s=>s.SetProperty(x=>x.RevokedUtc,(DateTimeOffset?)now),ct)==1?Results.NoContent():Results.NotFound();
    }
    private static IQueryable<LearningEnrollment> Active(LearningDbContext db,Guid tenant,Guid course,long actor,DateTimeOffset now)=>
        db.Enrollments.Where(x=>x.TenantId==tenant && x.CourseId==course && x.UserId==actor && x.RevokedUtc==null && x.StartsUtc<=now && x.EndsUtc>now);
    private static async Task<IResult> Read(Guid tenant,Guid course,LearningDbContext db,ILearningAccess access,ClaimsPrincipal user,HttpContext http,CancellationToken ct)
    {
        http.Response.Headers.CacheControl="private, no-store";
        var actor=LearningActor.Id(user);
        if(actor<=0 || await LearningCourseEndpoints.Allowed(db,access,user,tenant,course,false,ct) is not {Status:"Published"} ||
            !await Active(db,tenant,course,actor,DateTimeOffset.UtcNow).AnyAsync(ct))return Results.NotFound();
        var total=await db.Lessons.CountAsync(x=>x.TenantId==tenant && x.CourseId==course,ct);
        var items=await db.Progress.AsNoTracking().Where(x=>x.TenantId==tenant && x.CourseId==course && x.UserId==actor).Select(x=>new{x.LessonId,x.Percent,x.UpdatedUtc}).Take(1000).ToListAsync(ct);
        return Results.Ok(new{total,completed=items.Count(x=>x.Percent==100),percent=total==0?0:items.Sum(x=>x.Percent)/(decimal)total,items,verified=false});
    }
}
