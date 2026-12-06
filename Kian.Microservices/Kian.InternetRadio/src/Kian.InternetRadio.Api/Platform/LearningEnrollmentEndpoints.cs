#nullable enable
using System.Security.Claims;
using Kian.InternetRadio.Api.Tenancy;
using Kian.InternetRadio.DataAccess.Context;
using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;
namespace Kian.InternetRadio.Api.Platform;
internal static class LearningEnrollmentEndpoints
{
    internal static void Map(RouteGroupBuilder g)
    {
        g.MapPut("/courses/{course:guid}/enrollments/{actor:long}",Enroll);
        g.MapDelete("/courses/{course:guid}/enrollments/{actor:long}",Revoke);
        g.MapGet("/courses/{course:guid}/progress",Read);
        g.MapPut("/courses/{course:guid}/lessons/{lesson:guid}/progress",Save);
    }
    public sealed record EnrollmentInput(DateTimeOffset StartsUtc,DateTimeOffset EndsUtc,byte[]? RowVersion);
    private static async Task<IResult> Enroll(Guid tenant,Guid course,long actor,EnrollmentInput input,LearningDbContext db,RadioDbContext radio,TenantAccess access,ClaimsPrincipal user,CancellationToken ct)
    {
        if(await LearningEndpoints.Allowed(db,access,user,tenant,course,true,ct) is not {Status:"Published"})return Results.NotFound();
        if(actor<=0 || input.EndsUtc<=DateTimeOffset.UtcNow || input.EndsUtc<=input.StartsUtc || input.EndsUtc-input.StartsUtc>TimeSpan.FromDays(366))return Results.BadRequest();
        if(!await radio.CompanyUsers.AnyAsync(x=>x.UserId==actor && x.Company.PublicId==tenant && x.Company.IsActive && !x.Company.IsDeleted,ct))return Results.NotFound();
        await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
        if(!await db.Courses.AnyAsync(x=>x.TenantId==tenant && x.Id==course && x.Status=="Published",ct))return Results.NotFound();
        if(await db.Prerequisites.AnyAsync(x=>x.TenantId==tenant && x.CourseId==course && !db.Completions.Any(v=>v.TenantId==tenant && v.CourseId==x.RequiredCourseId && v.UserId==actor && v.RevokedUtc==null),ct))return Results.Conflict("Prerequisite completion required.");
        var row=await db.Enrollments.SingleOrDefaultAsync(x=>x.TenantId==tenant && x.CourseId==course && x.UserId==actor,ct);
        if(row is null)
        {
            if(input.RowVersion is not null)return Results.Conflict();
            row=new(){TenantId=tenant,CourseId=course,UserId=actor};db.Enrollments.Add(row);
        }
        else if(!LearningEndpoints.Version(row.RowVersion,input.RowVersion))return Results.Conflict();
        row.StartsUtc=input.StartsUtc;row.EndsUtc=input.EndsUtc;row.RevokedUtc=null;
        try{await db.SaveChangesAsync(ct);await tx.CommitAsync(ct);}catch(DbUpdateException){return Results.Conflict();}
        return Results.Ok(new{row.UserId,row.RowVersion,row.StartsUtc,row.EndsUtc});
    }
    private static async Task<IResult> Revoke(Guid tenant,Guid course,long actor,LearningDbContext db,TenantAccess access,ClaimsPrincipal user,CancellationToken ct)
    {
        if(await LearningEndpoints.Allowed(db,access,user,tenant,course,true,ct) is null)return Results.NotFound();
        var now=DateTimeOffset.UtcNow;
        return await db.Enrollments.Where(x=>x.TenantId==tenant && x.CourseId==course && x.UserId==actor && x.RevokedUtc==null)
            .ExecuteUpdateAsync(s=>s.SetProperty(x=>x.RevokedUtc,(DateTimeOffset?)now),ct)==1?Results.NoContent():Results.NotFound();
    }
    private static IQueryable<LearningEnrollment> Active(LearningDbContext db,Guid tenant,Guid course,long actor,DateTimeOffset now)=>
        db.Enrollments.Where(x=>x.TenantId==tenant && x.CourseId==course && x.UserId==actor && x.RevokedUtc==null && x.StartsUtc<=now && x.EndsUtc>now);
    private static async Task<IResult> Read(Guid tenant,Guid course,LearningDbContext db,TenantAccess access,ClaimsPrincipal user,HttpContext http,CancellationToken ct)
    {
        http.Response.Headers.CacheControl="private, no-store";
        var actor=AudienceEntitlement.Actor(user);
        if(actor<=0 || await LearningEndpoints.Allowed(db,access,user,tenant,course,false,ct) is not {Status:"Published"} ||
            !await Active(db,tenant,course,actor,DateTimeOffset.UtcNow).AnyAsync(ct))return Results.NotFound();
        var total=await db.Lessons.CountAsync(x=>x.TenantId==tenant && x.CourseId==course,ct);
        var items=await db.Progress.AsNoTracking().Where(x=>x.TenantId==tenant && x.CourseId==course && x.UserId==actor).Select(x=>new{x.LessonId,x.Percent,x.UpdatedUtc}).Take(1000).ToListAsync(ct);
        return Results.Ok(new{total,completed=items.Count(x=>x.Percent==100),percent=total==0?0:items.Sum(x=>x.Percent)/(decimal)total,items,verified=false});
    }
    public sealed record ProgressInput(int Percent);
    private static async Task<IResult> Save(Guid tenant,Guid course,Guid lesson,ProgressInput input,LearningDbContext db,LibraryDbContext library,TenantAccess access,ClaimsPrincipal user,HttpContext http,CancellationToken ct)
    {
        var actor=AudienceEntitlement.Actor(user);
        var parent=await LearningEndpoints.Allowed(db,access,user,tenant,course,false,ct);
        if(actor<=0 || parent is not {Status:"Published"})return Results.NotFound();
        if(input.Percent is <0 or >100)return Results.BadRequest();
        var item=await db.Lessons.AsNoTracking().SingleOrDefaultAsync(x=>x.TenantId==tenant && x.CourseId==course && x.Id==lesson,ct);
        if(item is null)return Results.NotFound();
        var now=DateTimeOffset.UtcNow;
        if(item.ContentId is Guid content && (!await PlaybackAccess.IsPublishedAsync(library,tenant,parent.CenterId,content,now,ct,PlaybackAccess.Region(http,http.RequestServices.GetRequiredService<IConfiguration>())) ||
            !await PlaybackAccess.EntitledAsync(library,tenant,content,actor,now,ct)))return Results.NotFound();
        await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
        if(!await Active(db,tenant,course,actor,DateTimeOffset.UtcNow).AnyAsync(ct) ||
            !await db.Courses.AnyAsync(x=>x.TenantId==tenant && x.Id==course && x.Status=="Published",ct))return Results.NotFound();
        var active=await Active(db,tenant,course,actor,DateTimeOffset.UtcNow).SingleAsync(ct);
        var days=(int)(DateTimeOffset.UtcNow-active.StartsUtc).TotalDays;
        if(await db.Releases.AnyAsync(x=>x.TenantId==tenant && x.CourseId==course && x.LessonId==lesson && x.DelayDays>days,ct))return Results.Conflict("Lesson is not released.");
        var row=await db.Progress.SingleOrDefaultAsync(x=>x.TenantId==tenant && x.CourseId==course && x.LessonId==lesson && x.UserId==actor,ct);
        if(row is null){row=new(){TenantId=tenant,CourseId=course,LessonId=lesson,UserId=actor};db.Progress.Add(row);}
        row.Percent=Math.Max(row.Percent,input.Percent);row.UpdatedUtc=DateTimeOffset.UtcNow;
        try{await db.SaveChangesAsync(ct);await tx.CommitAsync(ct);}catch(DbUpdateException){return Results.Conflict();}
        return Results.Ok(new{row.Percent,verified=false});
    }
}
