#nullable enable
using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;
namespace Kian.InternetRadio.Api.Platform;
internal static class LearningPlaybackAccess
{
    internal static async Task<bool> AllowedAsync(HttpContext http, Guid tenant, Guid center, Guid content, long actor, Guid? course, Guid? lesson, DateTimeOffset now, CancellationToken ct)
    {
        if(course is null && lesson is null)return true;
        if(course is null || lesson is null || course==Guid.Empty || lesson==Guid.Empty || actor<=0)return false;
        var db=http.RequestServices.GetService<LearningDbContext>();
        if(db is null)return false;
        var enrollment=await db.Enrollments.AsNoTracking().SingleOrDefaultAsync(x=>x.TenantId==tenant && x.CourseId==course && x.UserId==actor && x.RevokedUtc==null && x.StartsUtc<=now && x.EndsUtc>now,ct);
        if(enrollment is null)return false;
        var days=(int)(now-enrollment.StartsUtc).TotalDays;
        return await db.Courses.AnyAsync(x=>x.TenantId==tenant && x.CenterId==center && x.Id==course && x.Status=="Published",ct) &&
            await db.Lessons.AnyAsync(x=>x.TenantId==tenant && x.CourseId==course && x.Id==lesson && x.ContentId==content && (x.Kind=="Audio" || x.Kind=="Video"),ct) &&
            !await db.Releases.AnyAsync(x=>x.TenantId==tenant && x.CourseId==course && x.LessonId==lesson && x.DelayDays>days,ct) &&
            !await db.Prerequisites.AnyAsync(x=>x.TenantId==tenant && x.CourseId==course && !db.Completions.Any(v=>v.TenantId==tenant && v.CourseId==x.RequiredCourseId && v.UserId==actor && v.RevokedUtc==null),ct);
    }
}
