#nullable enable
using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;
namespace Kian.Learning.Business;
// Initial single-choice, one-submission assessment contract. No automatic course completion.
public static class LearningAssessmentEndpoints
{
    public static void Map(RouteGroupBuilder g)
    {
        var a=g.MapGroup("/courses/{course:guid}/assessments");
        a.MapPost("",Create);a.MapGet("",List);
        a.MapPost("/{assessment:guid}/questions",AddQuestion);
        a.MapPut("/{assessment:guid}/publish",Publish);
        a.MapGet("/{assessment:guid}",Read);
        a.MapPost("/{assessment:guid}/submit",Submit);
        a.MapPost("/{assessment:guid}/start",Start);
        a.MapGet("/{assessment:guid}/results",ResultsForOwner);
        a.MapPost("/{assessment:guid}/questions/copy",CopyQuestion);
    }
    public sealed record CreateInput(string Title,int PassPercent,int DurationMinutes=0);
    public sealed record QuestionInput(string Prompt,string[] Options,int CorrectIndex);
    public sealed record PublishInput(byte[]? RowVersion);
    public sealed record CopyInput(Guid SourceAssessmentId,Guid SourceQuestionId);
    public sealed record Answer(Guid QuestionId,int OptionIndex);
    public sealed record SubmitInput(Answer[] Answers);
    private static IQueryable<LearningAssessment> Rows(LearningDbContext db,Guid tenant,Guid course)=>db.Assessments.Where(x=>x.TenantId==tenant && x.CourseId==course);
    private static IQueryable<LearningQuestion> Questions(LearningDbContext db,Guid tenant,Guid course,Guid assessment)=>db.Questions.Where(x=>x.TenantId==tenant && x.CourseId==course && x.AssessmentId==assessment);
    private static Task<bool> Enrolled(LearningDbContext db,Guid tenant,Guid course,long actor,DateTimeOffset now,CancellationToken ct)=>
        db.Enrollments.AnyAsync(x=>x.TenantId==tenant && x.CourseId==course && x.UserId==actor && x.RevokedUtc==null && x.StartsUtc<=now && x.EndsUtc>now,ct);
    private static async Task<IResult> Create(Guid tenant,Guid course,CreateInput input,LearningDbContext db,ILearningAccess access,ClaimsPrincipal user,CancellationToken ct)
    {
        if(await LearningCourseEndpoints.Allowed(db,access,user,tenant,course,true,ct) is not {Status:"Draft" or "Published"})return Results.NotFound();
        if(!LearningCourseEndpoints.ValidTitle(input.Title)||input.PassPercent is <1 or >100||input.DurationMinutes is <0 or >180)return Results.BadRequest();
        await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
        if(!await db.Courses.AnyAsync(x=>x.TenantId==tenant && x.Id==course && x.Status!="Archived",ct)||await Rows(db,tenant,course).CountAsync(ct)>=50)return Results.Conflict();
        var row=new LearningAssessment{TenantId=tenant,CourseId=course,Title=input.Title.Trim(),PassPercent=input.PassPercent,DurationMinutes=input.DurationMinutes};
        db.Assessments.Add(row);try{await db.SaveChangesAsync(ct);await tx.CommitAsync(ct);}catch(DbUpdateException){return Results.Conflict();}
        return Results.Ok(new{row.Id,row.RowVersion});
    }
    private static async Task<IResult> AddQuestion(Guid tenant,Guid course,Guid assessment,QuestionInput input,LearningDbContext db,ILearningAccess access,ClaimsPrincipal user,CancellationToken ct)
    {
        if(await LearningCourseEndpoints.Allowed(db,access,user,tenant,course,true,ct) is not {Status:"Draft" or "Published"})return Results.NotFound();
        if(string.IsNullOrWhiteSpace(input.Prompt)||input.Prompt.Length>2000||input.Options is not {Length:>=2 and <=6}||
            input.Options.Any(x=>string.IsNullOrWhiteSpace(x)||x.Length>300)||input.Options.Select(x=>x.Trim()).Distinct(StringComparer.Ordinal).Count()!=input.Options.Length||
            input.CorrectIndex<0||input.CorrectIndex>=input.Options.Length)return Results.BadRequest();
        var options=JsonSerializer.Serialize(input.Options.Select(x=>x.Trim()));if(options.Length>4000)return Results.BadRequest();
        await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
        if(!await db.Courses.AnyAsync(x=>x.TenantId==tenant&&x.Id==course&&x.Status!="Archived",ct)||!await Rows(db,tenant,course).AnyAsync(x=>x.Id==assessment && x.Status=="Draft",ct)||await Questions(db,tenant,course,assessment).CountAsync(ct)>=50)return Results.Conflict();
        var row=new LearningQuestion{TenantId=tenant,CourseId=course,AssessmentId=assessment,Prompt=input.Prompt.Trim(),OptionsJson=options,CorrectIndex=input.CorrectIndex};
        db.Questions.Add(row);try{await db.SaveChangesAsync(ct);await tx.CommitAsync(ct);}catch(DbUpdateException){return Results.Conflict();}
        return Results.Ok(new{row.Id});
    }
    // Course-local reuse snapshots the question; never links mutable or foreign answer keys.
    private static async Task<IResult> CopyQuestion(Guid tenant,Guid course,Guid assessment,CopyInput input,LearningDbContext db,ILearningAccess access,ClaimsPrincipal user,CancellationToken ct)
    {
        if(await LearningCourseEndpoints.Allowed(db,access,user,tenant,course,true,ct) is not {Status:"Draft" or "Published"})return Results.NotFound();
        if(input.SourceAssessmentId==assessment)return Results.BadRequest();
        await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
        if(!await db.Courses.AnyAsync(x=>x.TenantId==tenant&&x.Id==course&&x.Status!="Archived",ct))return Results.Conflict();
        if(!await Rows(db,tenant,course).AnyAsync(x=>x.Id==assessment&&x.Status=="Draft",ct)||await Questions(db,tenant,course,assessment).CountAsync(ct)>=50)return Results.Conflict();
        var source=await Questions(db,tenant,course,input.SourceAssessmentId).AsNoTracking().SingleOrDefaultAsync(x=>x.Id==input.SourceQuestionId,ct);
        if(source is null)return Results.NotFound();
        var row=new LearningQuestion{TenantId=tenant,CourseId=course,AssessmentId=assessment,Prompt=source.Prompt,OptionsJson=source.OptionsJson,CorrectIndex=source.CorrectIndex};
        db.Questions.Add(row);try{await db.SaveChangesAsync(ct);await tx.CommitAsync(ct);}catch(DbUpdateException){return Results.Conflict();}
        return Results.Ok(new{row.Id});
    }
    private static async Task<IResult> ResultsForOwner(Guid tenant,Guid course,Guid assessment,LearningDbContext db,ILearningAccess access,ClaimsPrincipal user,HttpContext http,CancellationToken ct,int page=1,int size=25)
    {
        http.Response.Headers.CacheControl="private, no-store";
        if(await LearningCourseEndpoints.Allowed(db,access,user,tenant,course,true,ct) is null)return Results.NotFound();
        if(page is <1 or >1000||size is <1 or >100)return Results.BadRequest();
        var row=await Rows(db,tenant,course).AsNoTracking().SingleOrDefaultAsync(x=>x.Id==assessment,ct);
        if(row is null)return Results.NotFound();
        var attempts=await db.AssessmentAttempts.AsNoTracking().Where(x=>x.TenantId==tenant&&x.CourseId==course&&x.AssessmentId==assessment)
            .OrderBy(x=>x.UserId).Skip((page-1)*size).Take(size).Select(x=>new{x.UserId,x.ScorePercent,x.SubmittedUtc,passed=x.ScorePercent>=row.PassPercent}).ToListAsync(ct);
        return Results.Ok(new{items=attempts,page,size});
    }
    private static async Task<IResult> Publish(Guid tenant,Guid course,Guid assessment,PublishInput input,LearningDbContext db,ILearningAccess access,ClaimsPrincipal user,CancellationToken ct)
    {
        if(await LearningCourseEndpoints.Allowed(db,access,user,tenant,course,true,ct) is not {Status:"Published"})return Results.NotFound();
        await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
        var row=await Rows(db,tenant,course).SingleOrDefaultAsync(x=>x.Id==assessment,ct);
        if(row is null)return Results.NotFound();
        if(!await db.Courses.AnyAsync(x=>x.TenantId==tenant&&x.Id==course&&x.Status=="Published",ct)||!string.Equals(row.Status, "Draft", StringComparison.Ordinal)||!LearningCourseEndpoints.Version(row.RowVersion,input.RowVersion)||!await Questions(db,tenant,course,assessment).AnyAsync(ct))return Results.Conflict();
        row.Status="Published";try{await db.SaveChangesAsync(ct);await tx.CommitAsync(ct);}catch(DbUpdateException){return Results.Conflict();}
        return Results.Ok(new{row.Id,row.Status,row.RowVersion});
    }
    private static async Task<IResult> List(Guid tenant,Guid course,LearningDbContext db,ILearningAccess access,ClaimsPrincipal user,HttpContext http,CancellationToken ct)
    {
        http.Response.Headers.CacheControl="private, no-store";
        var parent=await LearningCourseEndpoints.Allowed(db,access,user,tenant,course,false,ct);if(parent is null)return Results.NotFound();
        var owner=await access.CanAccessCenterAsync(user,tenant,parent.CenterId,true,ct);
        if(!owner&&(!string.Equals(parent.Status, "Published", StringComparison.Ordinal)||!await Enrolled(db,tenant,course,LearningActor.Id(user),DateTimeOffset.UtcNow,ct)))return Results.NotFound();
        return Results.Ok(new{items=await Rows(db,tenant,course).AsNoTracking().Where(x=>owner||x.Status=="Published").OrderBy(x=>x.Title).ThenBy(x=>x.Id).Take(50).Select(x=>new{x.Id,x.Title,x.Status,x.PassPercent,x.DurationMinutes,x.RowVersion}).ToListAsync(ct)});
    }
    private static async Task<IResult> Read(Guid tenant,Guid course,Guid assessment,LearningDbContext db,ILearningAccess access,ClaimsPrincipal user,HttpContext http,CancellationToken ct)
    {
        http.Response.Headers.CacheControl="private, no-store";
        var parent=await LearningCourseEndpoints.Allowed(db,access,user,tenant,course,false,ct);if(parent is null)return Results.NotFound();
        var owner=await access.CanAccessCenterAsync(user,tenant,parent.CenterId,true,ct);
        var actor=LearningActor.Id(user);
        if(!owner&&(!string.Equals(parent.Status, "Published", StringComparison.Ordinal)||!await Enrolled(db,tenant,course,actor,DateTimeOffset.UtcNow,ct)))return Results.NotFound();
        var row=await Rows(db,tenant,course).AsNoTracking().SingleOrDefaultAsync(x=>x.Id==assessment && (owner||x.Status=="Published"),ct);
        if(row is null)return Results.NotFound();
        var start=await db.AssessmentStarts.AsNoTracking().SingleOrDefaultAsync(x=>x.TenantId==tenant&&x.CourseId==course&&x.AssessmentId==assessment&&x.UserId==actor,ct);
        var canView=owner||row.DurationMinutes==0||(start is not null&&start.DeadlineUtc>DateTimeOffset.UtcNow);
        var questions=canView?await Questions(db,tenant,course,assessment).AsNoTracking().OrderBy(x=>x.Id).Take(50).ToListAsync(ct):new List<LearningQuestion>();
        var attempt=await db.AssessmentAttempts.AsNoTracking().SingleOrDefaultAsync(x=>x.TenantId==tenant&&x.CourseId==course&&x.AssessmentId==assessment&&x.UserId==actor,ct);
        return Results.Ok(new{row.Id,row.Title,row.Status,row.PassPercent,row.DurationMinutes,row.RowVersion,startedUtc=start?.StartedUtc,deadlineUtc=start?.DeadlineUtc,questions=questions.Select(x=>new{x.Id,x.Prompt,options=JsonSerializer.Deserialize<string[]>(x.OptionsJson),correctIndex=owner?(int?)x.CorrectIndex:null}),result=attempt is null?null:new{attempt.ScorePercent,passed=attempt.ScorePercent>=row.PassPercent,attempt.SubmittedUtc}});
    }
    private static async Task<IResult> Start(Guid tenant,Guid course,Guid assessment,LearningDbContext db,ILearningAccess access,ClaimsPrincipal user,HttpContext http,CancellationToken ct)
    {
        http.Response.Headers.CacheControl="private, no-store";
        var actor=LearningActor.Id(user);
        if(actor<=0||await LearningCourseEndpoints.Allowed(db,access,user,tenant,course,false,ct) is not {Status:"Published"} parent)return Results.NotFound();
        if(await access.CanAccessCenterAsync(user,tenant,parent.CenterId,true,ct))return Results.NotFound();
        await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
        var now=DateTimeOffset.UtcNow;
        var enrollment=await db.Enrollments.AsNoTracking().SingleOrDefaultAsync(x=>x.TenantId==tenant&&x.CourseId==course&&x.UserId==actor&&x.RevokedUtc==null&&x.StartsUtc<=now&&x.EndsUtc>now,ct);
        if(enrollment is null||!await db.Courses.AnyAsync(x=>x.TenantId==tenant&&x.Id==course&&x.Status=="Published",ct))return Results.NotFound();
        var row=await Rows(db,tenant,course).AsNoTracking().SingleOrDefaultAsync(x=>x.Id==assessment&&x.Status=="Published",ct);
        if(row is null)return Results.NotFound();
        if(row.DurationMinutes==0||await db.AssessmentAttempts.AnyAsync(x=>x.TenantId==tenant&&x.CourseId==course&&x.AssessmentId==assessment&&x.UserId==actor,ct))return Results.Conflict();
        var start=await db.AssessmentStarts.SingleOrDefaultAsync(x=>x.TenantId==tenant&&x.CourseId==course&&x.AssessmentId==assessment&&x.UserId==actor,ct);
        if(start is null)
        {
            var deadline=now.AddMinutes(row.DurationMinutes);
            if(enrollment.EndsUtc<deadline)deadline=enrollment.EndsUtc;
            start=new LearningAssessmentStart{TenantId=tenant,CourseId=course,AssessmentId=assessment,UserId=actor,StartedUtc=now,DeadlineUtc=deadline};
            db.AssessmentStarts.Add(start);
            try{await db.SaveChangesAsync(ct);}catch(DbUpdateException){return Results.Conflict();}
        }
        if(start.DeadlineUtc<=now)return Results.StatusCode(410);
        await tx.CommitAsync(ct);
        return Results.Ok(new{start.StartedUtc,start.DeadlineUtc});
    }
    private static async Task<IResult> Submit(Guid tenant,Guid course,Guid assessment,SubmitInput input,LearningDbContext db,ILearningAccess access,ClaimsPrincipal user,HttpContext http,CancellationToken ct)
    {
        http.Response.Headers.CacheControl="private, no-store";
        var actor=LearningActor.Id(user);
        if(actor<=0||await LearningCourseEndpoints.Allowed(db,access,user,tenant,course,false,ct) is not {Status:"Published"} parent)return Results.NotFound();
        if(await access.CanAccessCenterAsync(user,tenant,parent.CenterId,true,ct))return Results.NotFound();
        if(input.Answers is not {Length:>=1 and <=50}||input.Answers.Any(x=>x is null)||input.Answers.Select(x=>x.QuestionId).Distinct().Count()!=input.Answers.Length)return Results.BadRequest();
        await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
        var now=DateTimeOffset.UtcNow;
        if(!await Enrolled(db,tenant,course,actor,now,ct)||!await db.Courses.AnyAsync(x=>x.TenantId==tenant&&x.Id==course&&x.Status=="Published",ct))return Results.NotFound();
        var row=await Rows(db,tenant,course).SingleOrDefaultAsync(x=>x.Id==assessment&&x.Status=="Published",ct);if(row is null)return Results.NotFound();
        if(await db.AssessmentAttempts.AnyAsync(x=>x.TenantId==tenant&&x.CourseId==course&&x.AssessmentId==assessment&&x.UserId==actor,ct))return Results.Conflict();
        if(row.DurationMinutes>0)
        {
            var start=await db.AssessmentStarts.AsNoTracking().SingleOrDefaultAsync(x=>x.TenantId==tenant&&x.CourseId==course&&x.AssessmentId==assessment&&x.UserId==actor,ct);
            if(start is null)return Results.Conflict("Start assessment first.");
            if(start.DeadlineUtc<=now)return Results.StatusCode(410);
        }
        var questions=await Questions(db,tenant,course,assessment).AsNoTracking().ToListAsync(ct);
        if(questions.Count==0||questions.Count!=input.Answers.Length)return Results.BadRequest();
        var score=ScoreAnswers(input,questions);
        if(score is null)return Results.BadRequest();

        var json=JsonSerializer.Serialize(input.Answers);if(json.Length>4000)return Results.BadRequest();
        db.AssessmentAttempts.Add(new LearningAssessmentAttempt{TenantId=tenant,CourseId=course,AssessmentId=assessment,UserId=actor,AnswersJson=json,ScorePercent=score.Value,SubmittedUtc=now});
        try{await db.SaveChangesAsync(ct);await tx.CommitAsync(ct);}catch(DbUpdateException){return Results.Conflict();}
        return Results.Ok(new{scorePercent=score.Value,passed=score.Value>=row.PassPercent,submittedUtc=now});
    }

    private static int? ScoreAnswers(SubmitInput input,List<LearningQuestion> questions)
    {
        var answers=input.Answers.ToDictionary(x=>x.QuestionId,x=>x.OptionIndex);int correct=0;
        foreach(var q in questions)
        {
            if(!answers.TryGetValue(q.Id,out var choice)||choice<0||choice>=(JsonSerializer.Deserialize<string[]>(q.OptionsJson)?.Length??0))return null;
            if(choice==q.CorrectIndex)correct++;
        }
        var score=100*correct/questions.Count;
        return score;
    }
}
