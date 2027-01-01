#nullable enable
using System.Security.Claims;
using Kian.Learning.Business;
using Kian.InternetRadio.Api.Tenancy;
using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;
namespace Kian.InternetRadio.Api.Platform;
internal static class LearningEndpoints
{
    internal static void Map(WebApplication app)
    {
        var g=app.MapGroup("/api/v1/tenants/{tenant:guid}/learning").RequireAuthorization().RequireRateLimiting("tenant-api");
        LearningCourseEndpoints.Map(g);
        LearningEnrollmentEndpoints.Map(g);
        LearningCourseManagement.Map(g);
        LearningPaths.Map(g);
        LearningCommerceEndpoints.Map(g);
        LearningAnalytics.Map(g);
        LearningCertificates.Map(g);
        LearningAssessmentEndpoints.Map(g);
        ClassroomEndpoints.Map(g);
        ClassroomLiveEndpoints.Map(g);
        ClassroomInteractiveEndpoints.Map(g);
    }
    internal static bool ValidTitle(string? title)=>!string.IsNullOrWhiteSpace(title)&&title.Length<=300;
    internal static async Task<LearningCourse?> Allowed(LearningDbContext db,TenantAccess access,ClaimsPrincipal user,Guid tenant,Guid course,bool owner,CancellationToken ct)
    {
        var row=await db.Courses.AsNoTracking().SingleOrDefaultAsync(x=>x.TenantId==tenant && x.Id==course,ct);
        return row is not null && await access.Centers(user,tenant,owner).AnyAsync(x=>x.PublicId==row.CenterId,ct)?row:null;
    }
    internal static bool Version(byte[] current,byte[]? supplied)=>supplied is {Length:8} && current.SequenceEqual(supplied);
}
