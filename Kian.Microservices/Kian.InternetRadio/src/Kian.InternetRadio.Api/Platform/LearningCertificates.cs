#nullable enable
using System.Security.Claims;
using Kian.Core.Globalization;
using Kian.InternetRadio.Api.Tenancy;
using Kian.InternetRadio.DataAccess.Context;
using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;
namespace Kian.InternetRadio.Api.Platform;
internal static class LearningCertificates
{
    internal static void Map(RouteGroupBuilder g)
    {
        g.MapPost("/courses/{course:guid}/certificates/{actor:long}",Issue);
        g.MapGet("/certificates",Mine);
        g.MapGet("/certificates/{certificate:guid}",Read);
        g.MapPost("/certificates/{certificate:guid}/revoke",Revoke);
    }
    private static object View(LearningCertificate x)=>new{x.Id,x.CourseId,x.CourseTitle,x.Culture,x.CompletedUtc,x.IssuedUtc,
        valid=x.RevokedUtc==null,x.RevokedUtc,evidence="HumanReviewedCompletion"};
    public sealed record IssueInput(string Culture);
    private static async Task<IResult> Issue(Guid tenant,Guid course,long actor,IssueInput input,LearningDbContext db,RadioDbContext radio,TenantAccess access,ClaimsPrincipal user,HttpContext http,CancellationToken ct)
    {
        http.Response.Headers.CacheControl="private, no-store";
        var issuer=AudienceEntitlement.Actor(user);
        var parent=await LearningEndpoints.Allowed(db,access,user,tenant,course,true,ct);
        if(parent is null || issuer<=0 || actor<=0 || actor==issuer)return Results.NotFound();
        var culture=LocalePolicy.CanonicalCulture(input.Culture);
        if(culture is null || culture.Length>32)return Results.BadRequest();
        if(!await radio.CompanyUsers.AnyAsync(x=>x.UserId==actor && x.Company.PublicId==tenant && x.Company.IsActive && !x.Company.IsDeleted,ct))return Results.NotFound();
        await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
        var row=await db.Courses.AsNoTracking().SingleOrDefaultAsync(x=>x.TenantId==tenant && x.Id==course && (x.Status=="Published" || x.Status=="Archived"),ct);
        if(row is null)return Results.NotFound();
        var completed=await db.Completions.AsNoTracking().SingleOrDefaultAsync(x=>x.TenantId==tenant && x.CourseId==course && x.UserId==actor,ct);
        if(completed is null || completed.RevokedUtc is not null)return Results.Conflict("Reviewed completion required.");
        var existing=await db.Certificates.AsNoTracking().SingleOrDefaultAsync(x=>x.TenantId==tenant && x.CourseId==course && x.UserId==actor,ct);
        if(existing is not null)return existing.RevokedUtc==null && string.Equals(existing.Culture, culture, StringComparison.Ordinal)?Results.Ok(View(existing)):Results.Conflict();
        var translation=await db.Translations.AsNoTracking().SingleOrDefaultAsync(x=>x.TenantId==tenant && x.CourseId==course && x.Culture==culture,ct);
        if(translation is null && !string.Equals(row.Culture, culture, StringComparison.Ordinal))return Results.Conflict("Course translation unavailable.");
        var cert=new LearningCertificate{TenantId=tenant,CourseId=course,UserId=actor,CourseTitle=translation?.Title??row.Title,
            Culture=culture,CompletedUtc=completed.VerifiedUtc,IssuedUtc=DateTimeOffset.UtcNow,IssuedBy=issuer};
        db.Certificates.Add(cert);
        try{await db.SaveChangesAsync(ct);await tx.CommitAsync(ct);}catch(DbUpdateException){return Results.Conflict();}
        return Results.Ok(View(cert));
    }
    private static async Task<IResult> Mine(Guid tenant,LearningDbContext db,TenantAccess access,ClaimsPrincipal user,HttpContext http,CancellationToken ct,int page=1,int size=25)
    {
        http.Response.Headers.CacheControl="private, no-store";
        var actor=AudienceEntitlement.Actor(user);
        if(actor<=0 || !await access.Companies(user).AnyAsync(x=>x.PublicId==tenant,ct))return Results.NotFound();
        if(page is <1 or >1000 || size is <1 or >100)return Results.BadRequest();
        var rows=await db.Certificates.AsNoTracking().Where(x=>x.TenantId==tenant && x.UserId==actor)
            .OrderByDescending(x=>x.IssuedUtc).ThenBy(x=>x.Id).Skip((page-1)*size).Take(size).ToListAsync(ct);
        return Results.Ok(rows.Select(View));
    }
    private static async Task<IResult> Read(Guid tenant,Guid certificate,LearningDbContext db,TenantAccess access,ClaimsPrincipal user,HttpContext http,CancellationToken ct)
    {
        http.Response.Headers.CacheControl="private, no-store";
        var actor=AudienceEntitlement.Actor(user);
        var row=await db.Certificates.AsNoTracking().SingleOrDefaultAsync(x=>x.TenantId==tenant && x.Id==certificate,ct);
        if(row is null || actor<=0)return Results.NotFound();
        if(await LearningEndpoints.Allowed(db,access,user,tenant,row.CourseId,actor!=row.UserId,ct) is null)return Results.NotFound();
        return Results.Ok(View(row));
    }
    public sealed record RevokeInput(string Reason);
    private static async Task<IResult> Revoke(Guid tenant,Guid certificate,RevokeInput input,LearningDbContext db,TenantAccess access,ClaimsPrincipal user,CancellationToken ct)
    {
        var actor=AudienceEntitlement.Actor(user);
        var row=await db.Certificates.AsNoTracking().SingleOrDefaultAsync(x=>x.TenantId==tenant && x.Id==certificate,ct);
        if(row is null || actor<=0 || await LearningEndpoints.Allowed(db,access,user,tenant,row.CourseId,true,ct) is null)return Results.NotFound();
        if(string.IsNullOrWhiteSpace(input.Reason) || input.Reason.Length>500)return Results.BadRequest();
        var now=DateTimeOffset.UtcNow;
        var changed=await db.Certificates.Where(x=>x.TenantId==tenant && x.Id==certificate && x.RevokedUtc==null)
            .ExecuteUpdateAsync(s=>s.SetProperty(x=>x.RevokedUtc,(DateTimeOffset?)now).SetProperty(x=>x.RevokedBy,(long?)actor)
                .SetProperty(x=>x.RevocationReason,input.Reason.Trim()),ct);
        return changed==1?Results.NoContent():Results.Conflict();
    }
}
