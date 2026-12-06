#nullable enable
using System.Security.Claims;
using Kian.Core.Globalization;
using Kian.InternetRadio.Api.Tenancy;
using Kian.InternetRadio.DataAccess.Context;
using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;
namespace Kian.InternetRadio.Api.Platform;
internal static class LearningCourseManagement
{
    internal static void Map(RouteGroupBuilder g)
    {
        g.MapPut("/courses/{course:guid}/instructors/{actor:long}",Assign);
        g.MapDelete("/courses/{course:guid}/instructors/{actor:long}",Remove);
        g.MapPut("/courses/{course:guid}/prerequisites/{required:guid}",Prerequisite);
        g.MapDelete("/courses/{course:guid}/prerequisites/{required:guid}",RemovePrerequisite);
        g.MapPut("/courses/{course:guid}/modules/{module:guid}/translations/{culture}",TranslateModule);
        g.MapPut("/courses/{course:guid}/lessons/{lesson:guid}/translations/{culture}",TranslateLesson);
        g.MapGet("/courses/{course:guid}/translations",Translations);
    }
    public sealed record InstructorInput(string Role,string DisplayName);
    private static async Task<IResult> Assign(Guid tenant,Guid course,long actor,InstructorInput input,LearningDbContext db,RadioDbContext radio,TenantAccess access,ClaimsPrincipal user,CancellationToken ct)
    {
        if(await LearningEndpoints.Allowed(db,access,user,tenant,course,true,ct) is null)return Results.NotFound();
        if(actor<=0 || input.Role is not ("Instructor" or "Assistant") || string.IsNullOrWhiteSpace(input.DisplayName) || input.DisplayName.Length>200)return Results.BadRequest();
        if(!await radio.CompanyUsers.AnyAsync(x=>x.UserId==actor && x.Company.PublicId==tenant && x.Company.IsActive && !x.Company.IsDeleted,ct))return Results.NotFound();
        await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
        if(!await db.Courses.AnyAsync(x=>x.TenantId==tenant && x.Id==course && x.Status!="Archived",ct))return Results.Conflict();
        var q=db.Instructors.Where(x=>x.TenantId==tenant && x.CourseId==course);
        var row=await q.SingleOrDefaultAsync(x=>x.UserId==actor,ct);
        if(row is null)
        {
            if(await q.CountAsync(ct)>=50)return Results.Conflict();
            row=new(){TenantId=tenant,CourseId=course,UserId=actor};db.Instructors.Add(row);
        }
        row.Role=input.Role;row.DisplayName=input.DisplayName.Trim();
        try{await db.SaveChangesAsync(ct);await tx.CommitAsync(ct);}catch(DbUpdateException){return Results.Conflict();}
        return Results.Ok(new{row.UserId,row.Role,row.DisplayName});
    }
    private static async Task<IResult> Remove(Guid tenant,Guid course,long actor,LearningDbContext db,TenantAccess access,ClaimsPrincipal user,CancellationToken ct)
    {
        if(await LearningEndpoints.Allowed(db,access,user,tenant,course,true,ct) is null)return Results.NotFound();
        return await db.Instructors.Where(x=>x.TenantId==tenant && x.CourseId==course && x.UserId==actor).ExecuteDeleteAsync(ct)==1?Results.NoContent():Results.NotFound();
    }
    // Only already published courses at the same center can become prerequisites of a draft.
    // Published curricula are immutable: this makes cycles impossible through these APIs.
    private static async Task<IResult> Prerequisite(Guid tenant,Guid course,Guid required,LearningDbContext db,TenantAccess access,ClaimsPrincipal user,CancellationToken ct)
    {
        var parent=await LearningEndpoints.Allowed(db,access,user,tenant,course,true,ct);
        if(parent is null)return Results.NotFound();
        if(course==required)return Results.BadRequest();
        await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
        if(!await db.Courses.AnyAsync(x=>x.TenantId==tenant && x.Id==course && x.Status=="Draft",ct))return Results.Conflict();
        if(!await db.Courses.AnyAsync(x=>x.TenantId==tenant && x.Id==required && x.CenterId==parent.CenterId && x.Status=="Published",ct))return Results.NotFound();
        var q=db.Prerequisites.Where(x=>x.TenantId==tenant && x.CourseId==course);
        if(await q.AnyAsync(x=>x.RequiredCourseId==required,ct))return Results.NoContent();
        if(await q.CountAsync(ct)>=20)return Results.Conflict();
        db.Prerequisites.Add(new(){TenantId=tenant,CourseId=course,RequiredCourseId=required});
        try{await db.SaveChangesAsync(ct);await tx.CommitAsync(ct);}catch(DbUpdateException){return Results.Conflict();}
        return Results.NoContent();
    }
    private static async Task<IResult> RemovePrerequisite(Guid tenant,Guid course,Guid required,LearningDbContext db,TenantAccess access,ClaimsPrincipal user,CancellationToken ct)
    {
        if(await LearningEndpoints.Allowed(db,access,user,tenant,course,true,ct) is null)return Results.NotFound();
        await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
        if(!await db.Courses.AnyAsync(x=>x.TenantId==tenant && x.Id==course && x.Status=="Draft",ct))return Results.Conflict();
        var n=await db.Prerequisites.Where(x=>x.TenantId==tenant && x.CourseId==course && x.RequiredCourseId==required).ExecuteDeleteAsync(ct);
        await tx.CommitAsync(ct);return n==1?Results.NoContent():Results.NotFound();
    }
    public sealed record TranslationInput(string Title,byte[]? RowVersion);
    private static async Task<IResult> TranslateModule(Guid tenant,Guid course,Guid module,string culture,TranslationInput input,LearningDbContext db,TenantAccess access,ClaimsPrincipal user,CancellationToken ct)
    {
        if(await LearningEndpoints.Allowed(db,access,user,tenant,course,true,ct) is null)return Results.NotFound();
        var canonical=LocalePolicy.CanonicalCulture(culture);
        if(canonical is null || canonical.Length>32 || !LearningEndpoints.ValidTitle(input.Title))return Results.BadRequest();
        await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
        if(!await db.Courses.AnyAsync(x=>x.TenantId==tenant && x.Id==course && x.Status=="Draft",ct))return Results.Conflict();
        if(!await db.Modules.AnyAsync(x=>x.TenantId==tenant && x.CourseId==course && x.Id==module,ct))return Results.NotFound();
        var q=db.ModuleTranslations.Where(x=>x.TenantId==tenant && x.CourseId==course && x.ModuleId==module);
        var row=await q.SingleOrDefaultAsync(x=>x.Culture==canonical,ct);
        if(row is null)
        {
            if(input.RowVersion is not null || await q.CountAsync(ct)>=32)return Results.Conflict();
            row=new(){TenantId=tenant,CourseId=course,ModuleId=module,Culture=canonical};db.ModuleTranslations.Add(row);
        }
        else if(!LearningEndpoints.Version(row.RowVersion,input.RowVersion))return Results.Conflict();
        row.Title=input.Title.Trim();
        try{await db.SaveChangesAsync(ct);await tx.CommitAsync(ct);}catch(DbUpdateException){return Results.Conflict();}
        return Results.Ok(new{row.Culture,row.RowVersion});
    }
    private static async Task<IResult> TranslateLesson(Guid tenant,Guid course,Guid lesson,string culture,TranslationInput input,LearningDbContext db,TenantAccess access,ClaimsPrincipal user,CancellationToken ct)
    {
        if(await LearningEndpoints.Allowed(db,access,user,tenant,course,true,ct) is null)return Results.NotFound();
        var canonical=LocalePolicy.CanonicalCulture(culture);
        if(canonical is null || canonical.Length>32 || !LearningEndpoints.ValidTitle(input.Title))return Results.BadRequest();
        await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
        if(!await db.Courses.AnyAsync(x=>x.TenantId==tenant && x.Id==course && x.Status=="Draft",ct))return Results.Conflict();
        if(!await db.Lessons.AnyAsync(x=>x.TenantId==tenant && x.CourseId==course && x.Id==lesson,ct))return Results.NotFound();
        var q=db.LessonTranslations.Where(x=>x.TenantId==tenant && x.CourseId==course && x.LessonId==lesson);
        var row=await q.SingleOrDefaultAsync(x=>x.Culture==canonical,ct);
        if(row is null)
        {
            if(input.RowVersion is not null || await q.CountAsync(ct)>=32)return Results.Conflict();
            row=new(){TenantId=tenant,CourseId=course,LessonId=lesson,Culture=canonical};db.LessonTranslations.Add(row);
        }
        else if(!LearningEndpoints.Version(row.RowVersion,input.RowVersion))return Results.Conflict();
        row.Title=input.Title.Trim();
        try{await db.SaveChangesAsync(ct);await tx.CommitAsync(ct);}catch(DbUpdateException){return Results.Conflict();}
        return Results.Ok(new{row.Culture,row.RowVersion});
    }
    private static async Task<IResult> Translations(Guid tenant,Guid course,LearningDbContext db,TenantAccess access,ClaimsPrincipal user,HttpContext http,CancellationToken ct)
    {
        http.Response.Headers.CacheControl="private, no-store";
        if(await LearningEndpoints.Allowed(db,access,user,tenant,course,true,ct) is null)return Results.NotFound();
        return Results.Ok(await db.Translations.AsNoTracking().Where(x=>x.TenantId==tenant && x.CourseId==course).OrderBy(x=>x.Culture).Take(32).ToListAsync(ct));
    }
}
