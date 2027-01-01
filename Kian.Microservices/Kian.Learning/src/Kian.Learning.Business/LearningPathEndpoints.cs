#nullable enable
using System.Security.Claims;
using Kian.Core.Globalization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;
namespace Kian.Learning.Business;
public static class LearningPathEndpoints
{
    public static void Map(RouteGroupBuilder g)
    {
        g.MapPost("/centers/{center:guid}/paths",Create);
        g.MapGet("/centers/{center:guid}/paths",List);
        g.MapGet("/paths/{path:guid}",Read);
        g.MapPut("/paths/{path:guid}/courses/{course:guid}",Add);
        g.MapPost("/paths/{path:guid}/publish",Publish);
        g.MapPut("/courses/{course:guid}/lessons/{lesson:guid}/release",Release);
        g.MapPost("/courses/{course:guid}/completions/{actor:long}",Verify);
        g.MapGet("/courses/{course:guid}/students",Students);
        g.MapPost("/courses/{course:guid}/completions/{actor:long}/revoke",RevokeCompletion);
    }
    public sealed record PathInput(string Title,string Culture);
    private static async Task<IResult> Create(Guid tenant,Guid center,PathInput input,LearningDbContext db,ILearningAccess access,ClaimsPrincipal user,CancellationToken ct)
    {
        if(!await access.CanAccessCenterAsync(user,tenant,center,true,ct))return Results.NotFound();
        var culture=LocalePolicy.CanonicalCulture(input.Culture);
        if(culture is null || culture.Length>32 || !LearningCourseEndpoints.ValidTitle(input.Title))return Results.BadRequest();
        var row=new LearningPath{TenantId=tenant,CenterId=center,Title=input.Title.Trim(),Culture=culture};db.Paths.Add(row);
        await db.SaveChangesAsync(ct);return Results.Ok(new{row.Id,row.RowVersion});
    }
    private static async Task<LearningPath?> Allowed(Guid tenant,Guid path,LearningDbContext db,ILearningAccess access,ClaimsPrincipal user,bool owner,CancellationToken ct)
    {
        var row=await db.Paths.AsNoTracking().SingleOrDefaultAsync(x=>x.TenantId==tenant && x.Id==path,ct);
        return row is not null && await access.CanAccessCenterAsync(user,tenant,row.CenterId,owner,ct)?row:null;
    }
    private static async Task<IResult> List(Guid tenant,Guid center,LearningDbContext db,ILearningAccess access,ClaimsPrincipal user,HttpContext http,CancellationToken ct,int page=1,int size=25)
    {
        http.Response.Headers.CacheControl="private, no-store";
        if(!await access.CanAccessCenterAsync(user,tenant,center,false,ct))return Results.NotFound();
        if(page is <1 or >1000 || size is <1 or >100)return Results.BadRequest();
        var owner=await access.CanAccessCenterAsync(user,tenant,center,true,ct);
        return Results.Ok(await db.Paths.AsNoTracking().Where(x=>x.TenantId==tenant && x.CenterId==center && (owner||x.Published))
            .OrderBy(x=>x.Title).ThenBy(x=>x.Id).Skip((page-1)*size).Take(size).ToListAsync(ct));
    }
    private static async Task<IResult> Read(Guid tenant,Guid path,LearningDbContext db,ILearningAccess access,ClaimsPrincipal user,HttpContext http,CancellationToken ct)
    {
        http.Response.Headers.CacheControl="private, no-store";
        var row=await Allowed(tenant,path,db,access,user,false,ct);
        if(row is null)return Results.NotFound();
        var owner=await access.CanAccessCenterAsync(user,tenant,row.CenterId,true,ct);
        if(!row.Published && !owner)return Results.NotFound();
        var actor=LearningActor.Id(user);
        var courses=await (from link in db.PathCourses where link.TenantId==tenant && link.PathId==path
            join course in db.Courses on new{link.TenantId,Id=link.CourseId} equals new{course.TenantId,course.Id}
            where course.CenterId==row.CenterId && (owner||course.Status=="Published")
            orderby link.Position select new{course.Id,course.Title,link.Position,
            completed=db.Completions.Any(x=>x.TenantId==tenant && x.CourseId==course.Id && x.UserId==actor && x.RevokedUtc==null)}).Take(100).ToListAsync(ct);
        var total=await db.PathCourses.CountAsync(x=>x.TenantId==tenant && x.PathId==path,ct);
        return Results.Ok(new{row.Id,row.Title,row.Culture,row.Published,row.RowVersion,courses,
            pathCompleted=row.Published && total>0 && courses.Count==total && courses.All(x=>x.completed)});
    }
    public sealed record PositionInput(int Position);
    private static async Task<IResult> Add(Guid tenant,Guid path,Guid course,PositionInput input,LearningDbContext db,ILearningAccess access,ClaimsPrincipal user,CancellationToken ct)
    {
        var row=await Allowed(tenant,path,db,access,user,true,ct);
        if(row is null)return Results.NotFound();
        if(input.Position is <1 or >100)return Results.BadRequest();
        await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
        if(!await db.Paths.AnyAsync(x=>x.TenantId==tenant && x.Id==path && !x.Published,ct))return Results.Conflict();
        if(!await db.Courses.AnyAsync(x=>x.TenantId==tenant && x.Id==course && x.CenterId==row.CenterId && x.Status=="Published",ct))return Results.NotFound();
        var link=await db.PathCourses.SingleOrDefaultAsync(x=>x.TenantId==tenant && x.PathId==path && x.CourseId==course,ct);
        if(link is null){link=new(){TenantId=tenant,PathId=path,CourseId=course};db.PathCourses.Add(link);}
        link.Position=input.Position;
        try{await db.SaveChangesAsync(ct);await tx.CommitAsync(ct);}catch(DbUpdateException){return Results.Conflict();}
        return Results.NoContent();
    }
    public sealed record PublishInput(byte[]? RowVersion);
    private static async Task<IResult> Publish(Guid tenant,Guid path,PublishInput input,LearningDbContext db,ILearningAccess access,ClaimsPrincipal user,CancellationToken ct)
    {
        if(await Allowed(tenant,path,db,access,user,true,ct) is null)return Results.NotFound();
        await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
        var row=await db.Paths.SingleAsync(x=>x.TenantId==tenant && x.Id==path,ct);
        if(row.Published || !LearningCourseEndpoints.Version(row.RowVersion,input.RowVersion))return Results.Conflict();
        var links=db.PathCourses.Where(x=>x.TenantId==tenant && x.PathId==path);
        if(!await links.AnyAsync(ct) || await links.AnyAsync(l=>!db.Courses.Any(c=>c.TenantId==tenant && c.Id==l.CourseId && c.CenterId==row.CenterId && c.Status=="Published"),ct))return Results.Conflict();
        row.Published=true;try{await db.SaveChangesAsync(ct);await tx.CommitAsync(ct);}catch(DbUpdateException){return Results.Conflict();}
        return Results.Ok(new{row.RowVersion});
    }
    public sealed record ReleaseInput(int DelayDays);
    private static async Task<IResult> Release(Guid tenant,Guid course,Guid lesson,ReleaseInput input,LearningDbContext db,ILearningAccess access,ClaimsPrincipal user,CancellationToken ct)
    {
        if(await LearningCourseEndpoints.Allowed(db,access,user,tenant,course,true,ct) is null)return Results.NotFound();
        if(input.DelayDays is <0 or >365)return Results.BadRequest();
        await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
        if(!await db.Courses.AnyAsync(x=>x.TenantId==tenant && x.Id==course && x.Status=="Draft",ct))return Results.Conflict();
        if(!await db.Lessons.AnyAsync(x=>x.TenantId==tenant && x.CourseId==course && x.Id==lesson,ct))return Results.NotFound();
        var row=await db.Releases.SingleOrDefaultAsync(x=>x.TenantId==tenant && x.CourseId==course && x.LessonId==lesson,ct);
        if(row is null){row=new(){TenantId=tenant,CourseId=course,LessonId=lesson};db.Releases.Add(row);}
        row.DelayDays=input.DelayDays;
        try{await db.SaveChangesAsync(ct);await tx.CommitAsync(ct);}catch(DbUpdateException){return Results.Conflict();}
        return Results.NoContent();
    }
    internal static Task<bool> Reviewer(Guid tenant,Guid course,LearningDbContext db,ILearningAccess access,ClaimsPrincipal user,bool verify,CancellationToken ct) =>
        ReviewerAsync(tenant,course,db,access.CanAccessCenterAsync,user,verify,ct);

    public static async Task<bool> ReviewerAsync(Guid tenant,Guid course,LearningDbContext db,
        Func<ClaimsPrincipal,Guid,Guid,bool,CancellationToken,Task<bool>> canAccess,ClaimsPrincipal user,bool verify,CancellationToken ct)
    {
        var row=await db.Courses.AsNoTracking().SingleOrDefaultAsync(x=>x.TenantId==tenant && x.Id==course,ct);
        if(row is not {Status:"Published"} || !await canAccess(user,tenant,row.CenterId,false,ct))return false;
        if(await canAccess(user,tenant,row.CenterId,true,ct))return true;
        var actor=LearningActor.Id(user);
        return actor>0 && await db.Instructors.AnyAsync(x=>x.TenantId==tenant && x.CourseId==course && x.UserId==actor && (!verify || x.Role=="Instructor"),ct);
    }
    private static async Task<IResult> Verify(Guid tenant,Guid course,long actor,LearningDbContext db,ILearningAccess access,ClaimsPrincipal user,CancellationToken ct)
    {
        var reviewer=LearningActor.Id(user);
        if(reviewer<=0 || actor<=0 || reviewer==actor || !await Reviewer(tenant,course,db,access,user,true,ct))return Results.NotFound();
        if(!await access.IsTenantMemberAsync(user,tenant,actor,ct))return Results.NotFound();
        await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
        if(!await Reviewer(tenant,course,db,access,user,true,ct))return Results.NotFound();
        var now=DateTimeOffset.UtcNow;
        if(!await db.Enrollments.AnyAsync(x=>x.TenantId==tenant && x.CourseId==course && x.UserId==actor && x.RevokedUtc==null && x.StartsUtc<=now && x.EndsUtc>now,ct))return Results.NotFound();
        var previous=await db.Completions.AsNoTracking().SingleOrDefaultAsync(x=>x.TenantId==tenant && x.CourseId==course && x.UserId==actor,ct);
        if(previous is not null)return previous.RevokedUtc is null?Results.NoContent():Results.Conflict("Completion revoked.");
        var lessons=db.Lessons.Where(x=>x.TenantId==tenant && x.CourseId==course);
        if(!await lessons.AnyAsync(ct) || await lessons.AnyAsync(l=>!db.Progress.Any(p=>p.TenantId==tenant && p.CourseId==course && p.LessonId==l.Id && p.UserId==actor && p.Percent==100),ct))return Results.Conflict();
        db.Completions.Add(new(){TenantId=tenant,CourseId=course,UserId=actor,VerifiedBy=reviewer,VerifiedUtc=now});
        try{await db.SaveChangesAsync(ct);await tx.CommitAsync(ct);}catch(DbUpdateException){return Results.Conflict();}
        return Results.NoContent();
    }
    public sealed record RevokeCompletionInput(string Reason);
    private static async Task<IResult> RevokeCompletion(Guid tenant,Guid course,long actor,RevokeCompletionInput input,LearningDbContext db,ILearningAccess access,ClaimsPrincipal user,CancellationToken ct)
    {
        var issuer=LearningActor.Id(user);
        if(issuer<=0 || issuer==actor || await LearningCourseEndpoints.Allowed(db,access,user,tenant,course,true,ct) is null)return Results.NotFound();
        if(string.IsNullOrWhiteSpace(input.Reason) || input.Reason.Length>500)return Results.BadRequest();
        await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
        var now=DateTimeOffset.UtcNow;
        var reason=input.Reason.Trim();
        var changed=await db.Completions.Where(x=>x.TenantId==tenant && x.CourseId==course && x.UserId==actor && x.RevokedUtc==null)
            .ExecuteUpdateAsync(s=>s.SetProperty(x=>x.RevokedUtc,(DateTimeOffset?)now).SetProperty(x=>x.RevokedBy,(long?)issuer).SetProperty(x=>x.RevocationReason,reason),ct);
        if(changed!=1)return Results.Conflict();
        await db.Certificates.Where(x=>x.TenantId==tenant && x.CourseId==course && x.UserId==actor && x.RevokedUtc==null)
            .ExecuteUpdateAsync(s=>s.SetProperty(x=>x.RevokedUtc,(DateTimeOffset?)now).SetProperty(x=>x.RevokedBy,(long?)issuer).SetProperty(x=>x.RevocationReason,reason),ct);
        await tx.CommitAsync(ct);return Results.NoContent();
    }
    private static async Task<IResult> Students(Guid tenant,Guid course,LearningDbContext db,ILearningAccess access,ClaimsPrincipal user,HttpContext http,CancellationToken ct,int page=1,int size=25)
    {
        http.Response.Headers.CacheControl="private, no-store";
        if(!await Reviewer(tenant,course,db,access,user,false,ct))return Results.NotFound();
        if(page is <1 or >1000 || size is <1 or >100)return Results.BadRequest();
        return Results.Ok(await db.Enrollments.AsNoTracking().Where(x=>x.TenantId==tenant && x.CourseId==course)
            .OrderBy(x=>x.UserId).Skip((page-1)*size).Take(size).Select(x=>new{x.UserId,x.StartsUtc,x.EndsUtc,x.RevokedUtc,x.RowVersion,
            completed=db.Completions.Any(v=>v.TenantId==tenant && v.CourseId==course && v.UserId==x.UserId && v.RevokedUtc==null)}).ToListAsync(ct));
    }
}
