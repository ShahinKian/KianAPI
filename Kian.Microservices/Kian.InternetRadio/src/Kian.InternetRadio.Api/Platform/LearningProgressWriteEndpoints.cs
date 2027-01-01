#nullable enable
using System.Security.Claims;
using Kian.InternetRadio.Api.Tenancy;
using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;
namespace Kian.InternetRadio.Api.Platform;
internal static class LearningProgressWriteEndpoints
{
    internal static void Map(RouteGroupBuilder g)
    {
        g.MapPut("/courses/{course:guid}/lessons/{lesson:guid}/progress",Save);
    }
    private static IQueryable<LearningEnrollment> Active(LearningDbContext db,Guid tenant,Guid course,long actor,DateTimeOffset now)=>
        db.Enrollments.Where(x=>x.TenantId==tenant && x.CourseId==course && x.UserId==actor && x.RevokedUtc==null && x.StartsUtc<=now && x.EndsUtc>now);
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
