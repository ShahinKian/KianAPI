#nullable enable
using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;
namespace Kian.Learning.Business;
public static class LearningAnalytics
{
    public static void Map(RouteGroupBuilder g)
    {
        g.MapGet("/courses/{course:guid}/analytics",Course);
        g.MapGet("/centers/{center:guid}/commerce-report",Commerce);
        g.MapGet("/centers/{center:guid}/pending-orders",Pending);
    }
    private static async Task<IResult> Course(Guid tenant,Guid course,LearningDbContext db,ILearningAccess access,ClaimsPrincipal user,HttpContext http,CancellationToken ct)
    {
        http.Response.Headers.CacheControl="private, no-store";
        if(!await LearningPathEndpoints.Reviewer(tenant,course,db,access,user,false,ct))return Results.NotFound();
        var now=DateTimeOffset.UtcNow;
        var active=db.Enrollments.AsNoTracking().Where(x=>x.TenantId==tenant && x.CourseId==course && x.RevokedUtc==null && x.StartsUtc<=now && x.EndsUtc>now);
        var lessons=db.Lessons.AsNoTracking().Where(x=>x.TenantId==tenant && x.CourseId==course);
        var progress=db.Progress.AsNoTracking().Where(x=>x.TenantId==tenant && x.CourseId==course && active.Any(e=>e.UserId==x.UserId));
        var activeCount=await active.LongCountAsync(ct);
        var lessonCount=await lessons.LongCountAsync(ct);
        var sum=await progress.SumAsync(x=>(long?)x.Percent,ct)??0;
        var reviewed=await active.LongCountAsync(e=>db.Completions.Any(v=>v.TenantId==tenant && v.CourseId==course && v.UserId==e.UserId && v.RevokedUtc==null),ct);
        return Results.Ok(new{activeStudents=activeCount,lessonCount,reviewedActiveStudents=reviewed,
            selfReportedAverage=activeCount==0 || lessonCount==0?0:Math.Round(sum/((decimal)activeCount*lessonCount),2),
            selfReported=true,assessmentVerified=false});
    }
    private static async Task<IResult> Commerce(Guid tenant,Guid center,LearningDbContext db,ILearningAccess access,ClaimsPrincipal user,HttpContext http,CancellationToken ct,DateTimeOffset? from=null,DateTimeOffset? to=null)
    {
        http.Response.Headers.CacheControl="private, no-store";
        if(!await access.CanAccessCenterAsync(user,tenant,center,true,ct))return Results.NotFound();
        var end=to??DateTimeOffset.UtcNow;var start=from??end.AddDays(-30);
        if(end<=start || end-start>TimeSpan.FromDays(366))return Results.BadRequest();
        var rows=await db.Orders.AsNoTracking().Where(x=>x.TenantId==tenant && x.Status=="Fulfilled" && x.FulfilledUtc>=start && x.FulfilledUtc<end &&
            db.Courses.Any(c=>c.TenantId==tenant && c.Id==x.CourseId && c.CenterId==center))
            .GroupBy(x=>x.Currency).Select(g=>new{currency=g.Key,fulfilled=g.LongCount(),free=g.LongCount(x=>x.Amount==0),recordedGross=g.Sum(x=>x.Amount)})
            .OrderBy(x=>x.currency).ToListAsync(ct);
        return Results.Ok(new{from=start,to=end,items=rows,providerVerified=false,settlement=false,basis="FulfilledUtc"});
    }
    private static async Task<IResult> Pending(Guid tenant,Guid center,LearningDbContext db,ILearningAccess access,ClaimsPrincipal user,HttpContext http,CancellationToken ct,int page=1,int size=25)
    {
        http.Response.Headers.CacheControl="private, no-store";
        if(!await access.CanAccessCenterAsync(user,tenant,center,true,ct))return Results.NotFound();
        if(page is <1 or >1000 || size is <1 or >100)return Results.BadRequest();
        var now=DateTimeOffset.UtcNow;
        return Results.Ok(await db.Orders.AsNoTracking().Where(x=>x.TenantId==tenant && x.Status=="Pending" && x.ExpiresUtc>now &&
            db.Courses.Any(c=>c.TenantId==tenant && c.Id==x.CourseId && c.CenterId==center))
            .OrderBy(x=>x.CreatedUtc).ThenBy(x=>x.Id).Skip((page-1)*size).Take(size)
            .Select(x=>new{x.Id,x.CourseId,x.UserId,x.Amount,x.Currency,x.ExpiresUtc}).ToListAsync(ct));
    }
}
