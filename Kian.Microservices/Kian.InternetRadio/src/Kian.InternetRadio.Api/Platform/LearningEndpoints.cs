#nullable enable
using System.Security.Claims;
using Kian.Core.Globalization;
using Kian.InternetRadio.Api.Tenancy;
using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;
namespace Kian.InternetRadio.Api.Platform;
internal static class LearningEndpoints
{
    internal static void Map(WebApplication app)
    {
        var g=app.MapGroup("/api/v1/tenants/{tenant:guid}/learning").RequireAuthorization().RequireRateLimiting("tenant-api");
        g.MapPost("/centers/{center:guid}/courses",Create);
        g.MapGet("/centers/{center:guid}/courses",Browse);
        g.MapGet("/courses/{course:guid}",Read);
        g.MapPut("/courses/{course:guid}/translations/{culture}",Translate);
        g.MapPost("/courses/{course:guid}/modules",Module);
        g.MapPost("/courses/{course:guid}/modules/{module:guid}/lessons",Lesson);
        g.MapPut("/courses/{course:guid}/status",UpdateStatus);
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
    public sealed record CourseInput(string Title,string Description,string Culture);
    private static async Task<IResult> Create(Guid tenant,Guid center,CourseInput input,LearningDbContext db,TenantAccess access,ClaimsPrincipal user,CancellationToken ct)
    {
        if(!await access.Centers(user,tenant,true).AnyAsync(x=>x.PublicId==center,ct))return Results.NotFound();
        var culture=LocalePolicy.CanonicalCulture(input.Culture);
        if(culture is null || culture.Length>32 || !ValidTitle(input.Title) || input.Description is null || input.Description.Length>4000)return Results.BadRequest();
        var row=new LearningCourse{TenantId=tenant,CenterId=center,Title=input.Title.Trim(),Description=input.Description,Culture=culture,CreatedUtc=DateTimeOffset.UtcNow};
        db.Courses.Add(row);await db.SaveChangesAsync(ct);return Results.Ok(new{row.Id,row.RowVersion});
    }
    private static async Task<IResult> Browse(Guid tenant,Guid center,LearningDbContext db,TenantAccess access,ClaimsPrincipal user,HttpContext http,CancellationToken ct,int page=1,int size=25)
    {
        http.Response.Headers.CacheControl="private, no-store";
        if(!await access.Centers(user,tenant).AnyAsync(x=>x.PublicId==center,ct))return Results.NotFound();
        if(page is <1 or >1000 || size is <1 or >100)return Results.BadRequest();
        var owner=await access.Centers(user,tenant,true).AnyAsync(x=>x.PublicId==center,ct);
        var culture=System.Globalization.CultureInfo.CurrentUICulture.Name;
        // Correlated FirstOrDefault is translated into SQL; the outer ToListAsync performs the I/O.
#pragma warning disable AsyncFixer02
        return Results.Ok(await db.Courses.AsNoTracking().Where(x=>x.TenantId==tenant && x.CenterId==center && (owner || x.Status=="Published"))
            .OrderBy(x=>x.Title).ThenBy(x=>x.Id).Skip((page-1)*size).Take(size)
            .Select(x=>new{x.Id,Title=db.Translations.Where(t=>t.TenantId==tenant && t.CourseId==x.Id && t.Culture==culture).Select(t=>t.Title).FirstOrDefault()??x.Title,x.Status,x.Culture}).ToListAsync(ct));
#pragma warning restore AsyncFixer02
    }
    private static async Task<IResult> Read(Guid tenant,Guid course,LearningDbContext db,TenantAccess access,ClaimsPrincipal user,HttpContext http,CancellationToken ct)
    {
        http.Response.Headers.CacheControl="private, no-store";
        var row=await Allowed(db,access,user,tenant,course,false,ct);
        if(row is null)return Results.NotFound();
        var owner=await access.Centers(user,tenant,true).AnyAsync(x=>x.PublicId==row.CenterId,ct);
        if(!owner && !string.Equals(row.Status, "Published", StringComparison.Ordinal))return Results.NotFound();
        var actor=AudienceEntitlement.Actor(user);var now=DateTimeOffset.UtcNow;
        var enrollment=await db.Enrollments.AsNoTracking().SingleOrDefaultAsync(x=>x.TenantId==tenant && x.CourseId==course && x.UserId==actor && x.RevokedUtc==null && x.StartsUtc<=now && x.EndsUtc>now,ct);
        var enrolled=enrollment is not null;
        var days=enrollment is null?-1:(int)(now-enrollment.StartsUtc).TotalDays;
        var culture=System.Globalization.CultureInfo.CurrentUICulture.Name;
        var translated=await db.Translations.AsNoTracking().SingleOrDefaultAsync(x=>x.TenantId==tenant && x.CourseId==course && x.Culture==culture,ct);
        // The translation subqueries are expression trees, not synchronous database calls.
#pragma warning disable AsyncFixer02
        var modules=await db.Modules.AsNoTracking().Where(x=>x.TenantId==tenant && x.CourseId==course).OrderBy(x=>x.Position).Take(100).Select(x=>new{x.Id,x.Position,Title=db.ModuleTranslations.Where(t=>t.TenantId==tenant && t.CourseId==course && t.ModuleId==x.Id && t.Culture==culture).Select(t=>t.Title).FirstOrDefault()??x.Title}).ToListAsync(ct);
        var lessons=await db.Lessons.AsNoTracking().Where(x=>x.TenantId==tenant && x.CourseId==course).OrderBy(x=>x.ModuleId).ThenBy(x=>x.Position).Take(1000)
            .Select(x=>new{x.Id,x.ModuleId,Title=db.LessonTranslations.Where(t=>t.TenantId==tenant && t.CourseId==course && t.LessonId==x.Id && t.Culture==culture).Select(t=>t.Title).FirstOrDefault()??x.Title,x.Kind,x.Position,contentId=owner||(enrolled && !db.Releases.Any(r=>r.TenantId==tenant && r.CourseId==course && r.LessonId==x.Id && r.DelayDays>days))?x.ContentId:null}).ToListAsync(ct);
#pragma warning restore AsyncFixer02
        var instructors=await db.Instructors.AsNoTracking().Where(x=>x.TenantId==tenant && x.CourseId==course).OrderBy(x=>x.DisplayName).ThenBy(x=>x.UserId).Take(50).Select(x=>new{x.DisplayName,x.Role}).ToListAsync(ct);
        var prerequisites=await db.Prerequisites.AsNoTracking().Where(x=>x.TenantId==tenant && x.CourseId==course).Select(x=>x.RequiredCourseId).Take(20).ToListAsync(ct);
        return Results.Ok(new{row.Id,row.CenterId,title=translated?.Title??row.Title,description=translated?.Description??row.Description,row.Status,row.RowVersion,enrolled,modules,lessons,instructors,prerequisites,prerequisitesVerified=prerequisites.Count==0 || await db.Completions.CountAsync(x=>x.TenantId==tenant && x.UserId==actor && x.RevokedUtc==null && prerequisites.Contains(x.CourseId),ct)==prerequisites.Count});
    }
    public sealed record TranslationInput(string Title,string Description,byte[]? RowVersion);
    private static async Task<IResult> Translate(Guid tenant,Guid course,string culture,TranslationInput input,LearningDbContext db,TenantAccess access,ClaimsPrincipal user,CancellationToken ct)
    {
        if(await Allowed(db,access,user,tenant,course,true,ct) is null)return Results.NotFound();
        var canonical=LocalePolicy.CanonicalCulture(culture);
        if(canonical is null || canonical.Length>32 || !ValidTitle(input.Title) || input.Description is null || input.Description.Length>4000)return Results.BadRequest();
        await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
        if(!await db.Courses.AnyAsync(x=>x.TenantId==tenant && x.Id==course && x.Status=="Draft",ct))return Results.Conflict();
        var q=db.Translations.Where(x=>x.TenantId==tenant && x.CourseId==course);
        var row=await q.SingleOrDefaultAsync(x=>x.Culture==canonical,ct);
        if(row is null)
        {
            if(input.RowVersion is not null || await q.CountAsync(ct)>=32)return Results.Conflict();
            row=new(){TenantId=tenant,CourseId=course,Culture=canonical};db.Translations.Add(row);
        }
        else if(!Version(row.RowVersion,input.RowVersion))return Results.Conflict();
        row.Title=input.Title.Trim();row.Description=input.Description;
        try{await db.SaveChangesAsync(ct);await tx.CommitAsync(ct);}catch(DbUpdateException){return Results.Conflict();}
        return Results.Ok(new{row.Culture,row.RowVersion});
    }
    public sealed record ModuleInput(string Title,int Position);
    private static async Task<IResult> Module(Guid tenant,Guid course,ModuleInput input,LearningDbContext db,TenantAccess access,ClaimsPrincipal user,CancellationToken ct)
    {
        if(await Allowed(db,access,user,tenant,course,true,ct) is null)return Results.NotFound();
        if(!ValidTitle(input.Title) || input.Position is <1 or >1000)return Results.BadRequest();
        await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
        if(!await db.Courses.AnyAsync(x=>x.TenantId==tenant && x.Id==course && x.Status=="Draft",ct) ||
            await db.Modules.CountAsync(x=>x.TenantId==tenant && x.CourseId==course,ct)>=100)return Results.Conflict();
        var row=new LearningModule{TenantId=tenant,CourseId=course,Title=input.Title.Trim(),Position=input.Position};db.Modules.Add(row);
        try{await db.SaveChangesAsync(ct);await tx.CommitAsync(ct);}catch(DbUpdateException){return Results.Conflict();}
        return Results.Ok(new{row.Id});
    }
    public sealed record LessonInput(string Title,string Kind,Guid? ContentId,int Position);
    private static async Task<IResult> Lesson(Guid tenant,Guid course,Guid module,LessonInput input,LearningDbContext db,LibraryDbContext library,TenantAccess access,ClaimsPrincipal user,CancellationToken ct)
    {
        var parent=await Allowed(db,access,user,tenant,course,true,ct);
        if(parent is null)return Results.NotFound();
        if(!ValidTitle(input.Title) || input.Position is <1 or >1000 || input.Kind is not ("Audio" or "Video" or "Offline") ||
            (string.Equals(input.Kind, "Offline", StringComparison.Ordinal))!=(input.ContentId is null))return Results.BadRequest();
        if(input.ContentId is Guid content && !await library.Contents.AnyAsync(x=>x.TenantId==tenant && x.Id==content && x.MediaKind==input.Kind,ct))return Results.NotFound();
        await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
        if(!await db.Courses.AnyAsync(x=>x.TenantId==tenant && x.Id==course && x.Status=="Draft",ct) ||
            await db.Lessons.CountAsync(x=>x.TenantId==tenant && x.CourseId==course,ct)>=1000)return Results.Conflict();
        if(!await db.Modules.AnyAsync(x=>x.TenantId==tenant && x.CourseId==course && x.Id==module,ct))return Results.NotFound();
        var row=new LearningLesson{TenantId=tenant,CourseId=course,ModuleId=module,Title=input.Title.Trim(),Kind=input.Kind,ContentId=input.ContentId,Position=input.Position};
        db.Lessons.Add(row);try{await db.SaveChangesAsync(ct);await tx.CommitAsync(ct);}catch(DbUpdateException){return Results.Conflict();}
        return Results.Ok(new{row.Id});
    }
    public sealed record StatusInput(string Status,byte[]? RowVersion);
    private static async Task<IResult> UpdateStatus(Guid tenant,Guid course,StatusInput input,LearningDbContext db,TenantAccess access,ClaimsPrincipal user,CancellationToken ct)
    {
        if(await Allowed(db,access,user,tenant,course,true,ct) is null)return Results.NotFound();
        await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
        var row=await db.Courses.SingleAsync(x=>x.TenantId==tenant && x.Id==course,ct);
        if(!Version(row.RowVersion,input.RowVersion))return Results.Conflict();
        if(!(string.Equals(row.Status, "Draft", StringComparison.Ordinal) && string.Equals(input.Status, "Published", StringComparison.Ordinal) || string.Equals(row.Status, "Published", StringComparison.Ordinal) && string.Equals(input.Status, "Archived", StringComparison.Ordinal)))return Results.Conflict();
        if(string.Equals(input.Status, "Published", StringComparison.Ordinal) && !await db.Lessons.AnyAsync(x=>x.TenantId==tenant && x.CourseId==course,ct))return Results.Conflict();
        row.Status=input.Status;try{await db.SaveChangesAsync(ct);await tx.CommitAsync(ct);}catch(DbUpdateException){return Results.Conflict();}
        return Results.Ok(new{row.Status,row.RowVersion});
    }
}
