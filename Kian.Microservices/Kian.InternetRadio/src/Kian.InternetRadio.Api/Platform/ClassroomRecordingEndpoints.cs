#nullable enable
using System.Security.Claims;
using Kian.InternetRadio.Api.Tenancy;
using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;
namespace Kian.InternetRadio.Api.Platform;
// Operator-managed import only. Never accepts external file URLs or bypasses media processing.
internal static class ClassroomRecordingEndpoints
{
    internal static void Map(RouteGroupBuilder room)
    {
        room.MapPost("/recordings",Request);
        room.MapGet("/recordings",List);
        room.MapPut("/recordings/{recording:guid}/review",Review);
        room.MapDelete("/recordings/{recording:guid}",Cancel);
        ClassroomRecordingLifecycle.Map(room);
    }
    private static IQueryable<ClassroomRecording> Rows(LearningDbContext db,Guid tenant,Guid course,Guid session)=>
        db.ClassroomRecordings.Where(x=>x.TenantId==tenant && x.CourseId==course && x.SessionId==session);
    private static async Task<bool> PrivateDraft(LibraryDbContext db,Guid tenant,Guid content,CancellationToken ct)=>
        await db.Contents.AnyAsync(x=>x.TenantId==tenant && x.Id==content && x.Status=="Draft" && x.MediaKind=="Video" && x.ClassroomPrivate,ct);
    public sealed record RecordingInput(Guid ContentId,int RetentionDays,bool NoticeAndRightsConfirmed);
    private static async Task<IResult> Request(Guid tenant,Guid course,Guid session,RecordingInput input,LearningDbContext db,LibraryDbContext library,TenantAccess access,ClaimsPrincipal user,HttpContext http,IConfiguration config,CancellationToken ct)
    {
        http.Response.Headers.CacheControl="private, no-store";
        if(!config.GetValue<bool>("Learning:Interactive:RecordingImportEnabled"))return Results.NotFound();
        var actor=AudienceEntitlement.Actor(user);
        if(actor<=0 || await LearningEndpoints.Allowed(db,access,user,tenant,course,true,ct) is not {Status:"Published"})return Results.NotFound();
        if(input.ContentId==Guid.Empty || input.RetentionDays is <1 or >365 || !input.NoticeAndRightsConfirmed)return Results.BadRequest();
        if(!await PrivateDraft(library,tenant,input.ContentId,ct))return Results.NotFound();
        await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
        var now=DateTimeOffset.UtcNow;
        if(!await db.ClassroomSessions.AnyAsync(x=>x.TenantId==tenant && x.CourseId==course && x.Id==session && x.Mode!="Physical" && x.Status!="Cancelled" && x.EndsUtc<=now,ct) ||
            !await db.ClassroomInteractivePolicies.AnyAsync(x=>x.TenantId==tenant && x.CourseId==course && x.SessionId==session,ct))return Results.NotFound();
        if(await Rows(db,tenant,course,session).CountAsync(ct)>=5 || await db.ClassroomRecordings.AnyAsync(x=>x.TenantId==tenant && x.ContentId==input.ContentId,ct))return Results.Conflict();
        var row=new ClassroomRecording{TenantId=tenant,CourseId=course,SessionId=session,ContentId=input.ContentId,RequestedBy=actor,RequestedUtc=now,RetainUntilUtc=now.AddDays(input.RetentionDays)};
        db.ClassroomRecordings.Add(row);
        try{await db.SaveChangesAsync(ct);await tx.CommitAsync(ct);}catch(DbUpdateException){return Results.Conflict();}
        return Results.Ok(new{row.Id,row.ContentId,row.Status,row.RowVersion,captureStarted=false,publicationAvailable=false});
    }
    private static async Task<IResult> List(Guid tenant,Guid course,Guid session,LearningDbContext db,TenantAccess access,ClaimsPrincipal user,HttpContext http,CancellationToken ct)
    {
        http.Response.Headers.CacheControl="private, no-store";
        if(await LearningEndpoints.Allowed(db,access,user,tenant,course,true,ct) is null)return Results.NotFound();
        var rows=await Rows(db,tenant,course,session).AsNoTracking().OrderBy(x=>x.RequestedUtc).Take(5)
            .Select(x=>new{x.Id,x.ContentId,x.Status,x.RequestedUtc,x.RetainUntilUtc,x.AssetId,x.ReviewedUtc,x.ReviewedBy,x.WithdrawnUtc,x.WithdrawalReason,x.ArchivedUtc,x.RowVersion}).ToListAsync(ct);
        return Results.Ok(new{items=rows,publicationAvailable=false,retentionEnforced=false});
    }
    public sealed record ReviewInput(Guid AssetId,byte[]? RowVersion,bool RecordingReviewed);
    private static async Task<IResult> Review(Guid tenant,Guid course,Guid session,Guid recording,ReviewInput input,LearningDbContext db,LibraryDbContext library,TenantAccess access,ClaimsPrincipal user,HttpContext http,IConfiguration config,CancellationToken ct)
    {
        http.Response.Headers.CacheControl="private, no-store";
        if(!config.GetValue<bool>("Learning:Interactive:RecordingImportEnabled"))return Results.NotFound();
        var actor=AudienceEntitlement.Actor(user);
        if(actor<=0 || await LearningEndpoints.Allowed(db,access,user,tenant,course,true,ct) is null)return Results.NotFound();
        if(!input.RecordingReviewed || input.AssetId==Guid.Empty)return Results.BadRequest();
        var media=http.RequestServices.GetService<MediaAssetDbContext>();if(media is null)return Results.StatusCode(503);
        await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
        var row=await Rows(db,tenant,course,session).SingleOrDefaultAsync(x=>x.Id==recording,ct);
        var now=DateTimeOffset.UtcNow;
        if(row is null || row.RequestedBy==actor || row.WithdrawnUtc!=null || row.RetainUntilUtc<=now)return Results.NotFound();
        if(!string.Equals(row.Status, "Requested", StringComparison.Ordinal) || !LearningEndpoints.Version(row.RowVersion,input.RowVersion))return Results.Conflict();
        if(!await PrivateDraft(library,tenant,row.ContentId,ct) ||
            !await media.Assets.AnyAsync(x=>x.TenantId==tenant && x.ContentId==row.ContentId && x.Id==input.AssetId && x.Status=="Ready" && x.ContentType=="video/mp4",ct))return Results.NotFound();
        var reserved=await db.ClassroomCaptures.AsNoTracking().SingleOrDefaultAsync(x=>x.TenantId==tenant && x.CourseId==course && x.SessionId==session && x.ImportRecordingId==recording,ct);
        if(reserved is not null && reserved.Id!=input.AssetId)return Results.Conflict("Review must match reserved capture asset.");
        row.AssetId=input.AssetId;row.Status="Reviewed";row.ReviewedBy=actor;row.ReviewedUtc=now;
        try{await db.SaveChangesAsync(ct);await tx.CommitAsync(ct);}catch(DbUpdateException){return Results.Conflict();}
        return Results.Ok(new{row.Id,row.Status,row.RowVersion,publicationAvailable=false});
    }
    private static async Task<IResult> Cancel(Guid tenant,Guid course,Guid session,Guid recording,LearningDbContext db,TenantAccess access,ClaimsPrincipal user,HttpContext http,CancellationToken ct)
    {
        http.Response.Headers.CacheControl="private, no-store";
        if(await LearningEndpoints.Allowed(db,access,user,tenant,course,true,ct) is null)return Results.NotFound();
        var now=DateTimeOffset.UtcNow;
        var actor=AudienceEntitlement.Actor(user);
        if(actor<=0)return Results.NotFound();
        // Cancel closes access and schedules private-content archival, preserving any earlier withdrawal audit.
        var changed=await Rows(db,tenant,course,session).Where(x=>x.Id==recording && x.Status=="Requested")
            .ExecuteUpdateAsync(s=>s.SetProperty(x=>x.Status,"Cancelled")
                .SetProperty(x=>x.WithdrawnBy,x=>x.WithdrawnUtc==null?(long?)actor:x.WithdrawnBy)
                .SetProperty(x=>x.WithdrawalReason,x=>x.WithdrawnUtc==null?"Recording cancelled":x.WithdrawalReason)
                .SetProperty(x=>x.CleanupCheckUtc,x=>x.WithdrawnUtc==null?(DateTimeOffset?)now:x.CleanupCheckUtc)
                .SetProperty(x=>x.WithdrawnUtc,x=>x.WithdrawnUtc??now),ct);
        return changed==1?Results.NoContent():Results.NotFound();
    }
}
