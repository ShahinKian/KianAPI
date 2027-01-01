#nullable enable
using System.Security.Claims;
using Kian.InternetRadio.Api.Tenancy;
using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Api.Platform;

// Owner review is an explicit assertion of publication rights, not automatic clearance.
internal static class LiveReplayRights
{
    internal static void Map(RouteGroupBuilder group)
    {
        group.MapGet("/channels/{channel:guid}/recordings/{recording:guid}/replay-rights",Read);
        group.MapPut("/channels/{channel:guid}/recordings/{recording:guid}/replay-rights",Review);
    }
    private static IQueryable<LiveRecording> Rows(StreamingDbContext db,Guid tenant,Guid channel,Guid recording)=>
        db.LiveRecordingRows.Where(x=>x.TenantId==tenant && x.ChannelId==channel && x.Id==recording);
    private static async Task<IResult> Read(Guid tenant,Guid channel,Guid recording,StreamingDbContext db,TenantAccess access,ClaimsPrincipal user,HttpContext http,CancellationToken ct)
    {
        http.Response.Headers.CacheControl="private, no-store";
        if(await LiveRecordingEndpoints.Allowed(tenant,channel,db,access,user,ct) is null)return Results.NotFound();
        var row=await Rows(db,tenant,channel,recording).AsNoTracking().SingleOrDefaultAsync(ct);
        if(row is null)return Results.NotFound();
        var programmes=await db.LiveScheduleRows.AsNoTracking().Where(x=>x.ChannelId==channel && row.EndedUtc!=null &&
            x.StartUtc<row.EndedUtc && x.EndUtc>row.StartedUtc).OrderBy(x=>x.StartUtc).ThenBy(x=>x.Id).Take(21)
            .Select(x=>new{x.Id,x.Title,x.StartUtc,x.EndUtc}).ToListAsync(ct);
        return Results.Ok(new{row.Id,row.ReplayApproved,row.ReplayUntilUtc,row.ReplayReviewedUtc,row.ReplayRevision,row.ReplayNote,
            programmes=programmes.Take(20),truncated=programmes.Count>20,association="ObservedOverlap",programmeComplete=false});
    }
    public sealed record ReviewRequest(bool Approved,DateTimeOffset? UntilUtc,string? Note,int Revision);
    private static async Task<IResult> Review(Guid tenant,Guid channel,Guid recording,ReviewRequest input,StreamingDbContext db,TenantAccess access,ClaimsPrincipal user,HttpContext http,CancellationToken ct)
    {
        http.Response.Headers.CacheControl="private, no-store";
        var actor=AudienceEntitlement.Actor(user);
        var policy=await LiveRecordingEndpoints.Allowed(tenant,channel,db,access,user,ct);
        if(actor<=0 || policy is null)return Results.NotFound();
        var note=input.Note?.Trim();
        if(input.Revision<0 || input.Revision==int.MaxValue || note is null || note.Length is <1 or >500 || (!input.Approved && input.UntilUtc!=null))return Results.BadRequest();
        var now=DateTimeOffset.UtcNow;
        await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
        var rows=Rows(db,tenant,channel,recording);
        var row=await rows.AsNoTracking().SingleOrDefaultAsync(ct);
        if(row is null)return Results.NotFound();
        if(row.ReplayRevision!=input.Revision)return Results.Conflict();
        if(input.Approved && (!AudienceReplayPolicy.Eligible(policy.Enabled,policy.RecordingEnabled,policy.CatchupEnabled,policy.ClassroomOnly,policy.DvrSeconds) ||
            !string.Equals(row.Status, "Archived", StringComparison.Ordinal) || row.GenerationId==null || row.PublisherLeaseId==null ||
            !AudienceReplayPolicy.WithinWindow(row.StartedUtc,row.EndedUtc,row.RetainUntilUtc,now,policy.DvrSeconds) ||
            !ReplayReviewPolicy.ValidDeadline(input.UntilUtc,row.RetainUntilUtc,row.StartedUtc,now,policy.DvrSeconds)))return Results.BadRequest();
        var changed=await rows.Where(x=>x.ReplayRevision==input.Revision).ExecuteUpdateAsync(s=>s
            .SetProperty(x=>x.ReplayApproved,input.Approved).SetProperty(x=>x.ReplayUntilUtc,input.UntilUtc)
            .SetProperty(x=>x.ReplayReviewedUtc,(DateTimeOffset?)now).SetProperty(x=>x.ReplayReviewedBy,(long?)actor)
            .SetProperty(x=>x.ReplayNote,note).SetProperty(x=>x.ReplayRevision,x=>x.ReplayRevision+1),ct);
        if(changed!=1)return Results.Conflict();
        await tx.CommitAsync(ct);
        return Results.Ok(new{recording,replayApproved=input.Approved,replayUntilUtc=input.UntilUtc,replayRevision=input.Revision+1});
    }
}
