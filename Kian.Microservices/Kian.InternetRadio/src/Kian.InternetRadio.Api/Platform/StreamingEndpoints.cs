using System.Security.Claims;
using Kian.InternetRadio.Api.Tenancy;
using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Api.Platform;

public static class StreamingEndpoints
{
    public static void Map(WebApplication app)
    {
        var group = app.MapGroup("/api/v1/tenants/{tenant:guid}/streaming").RequireAuthorization().RequireRateLimiting("tenant-api");
        group.MapGet("/channels", List);
        LiveChannelManagement.Map(group);
        LiveIngestManagement.Map(group);
        LivePublisherEndpoints.Map(group);
        LiveRuntimeEndpoints.Map(group);
        LiveFailoverEndpoints.Map(group);
        LiveAudienceEndpoints.Map(group);
        LiveHlsEndpoints.Map(group);
        LiveTranscodingProfiles.Map(group);
        LiveTranscodingStatus.Map(group);
        LiveRenditionDelivery.Map(group);
        LiveRecordingEndpoints.Map(group);
        LiveRecordingPlayback.Map(group);
        LiveAudienceReplay.Map(group);
        LiveReplayRights.Map(group);
        LiveDvrAggregate.Map(group);
        LiveRecordingConversion.Map(group);
        LiveAdvertisingEndpoints.Map(group);
        LiveAdDelivery.Map(group);
        LiveAdAnalytics.Map(group);
        MediaMtxAuthEndpoints.Map(app);
        group.MapPost("/centers/{center:guid}/channels", Create);
        group.MapPost("/channels/{channel:guid}/sources", AddSource).RequireAuthorization("PlatformAdmin");
        group.MapPost("/channels/{channel:guid}/outputs", AddOutput).RequireAuthorization("PlatformAdmin");
        group.MapPost("/channels/{channel:guid}/schedule", AddSchedule);
        group.MapGet("/channels/{channel:guid}/schedule", Schedule);
        group.MapPost("/channels/{channel:guid}/breaks", AddBreak).RequireAuthorization("PlatformAdmin");
        group.MapPost("/channels/{channel:guid}/health", AddHealth).RequireAuthorization("PlatformAdmin");
    }

    private static async Task<LiveChannel?> Find(Guid tenant, Guid channel, StreamingDbContext db,
        TenantAccess access, ClaimsPrincipal user, bool owner, CancellationToken ct)
    {
        var result = await db.LiveChannelRows.AsNoTracking().SingleOrDefaultAsync(x => x.TenantId == tenant && x.Id == channel, ct);
        if (result is null || !await access.Centers(user, tenant, owner).AnyAsync(x => x.PublicId == result.CenterId, ct)) return null;
        return result;
    }

    private static async Task<IResult> List(Guid tenant, StreamingDbContext db, TenantAccess access, ClaimsPrincipal user,
        HttpContext http,CancellationToken ct, int page = 1, int size = 25)
    {
        http.Response.Headers.CacheControl="private, no-store";
        if (page is < 1 or > 100000 || size is < 1 or > 100) return Results.BadRequest();
        if (!await access.Companies(user).AnyAsync(x => x.PublicId == tenant, ct)) return Results.NotFound();
        var centers = await access.Centers(user, tenant).Select(x => x.PublicId).ToListAsync(ct);
        var now=DateTimeOffset.UtcNow;
        var online=LiveRuntimeEndpoints.ReadyLeases(db,tenant,now);
        return Results.Ok(await db.LiveChannelRows.AsNoTracking().Where(x => x.TenantId == tenant && centers.Contains(x.CenterId) && x.Enabled && !x.ClassroomOnly)
            .OrderBy(x => x.Id).Skip((page-1)*size).Take(size).Select(x => new { x.Id, x.Title, x.Description, x.MediaKind,
                Status=online.Any(l=>l.ChannelId==x.Id)?"Online":"Offline", x.AllowAds, x.DvrSeconds, x.CatchupEnabled }).ToListAsync(ct));
    }

    private static async Task<IResult> Create(Guid tenant, Guid center, LiveChannelManagement.ChannelRequest input, StreamingDbContext db,
        TenantAccess access, ClaimsPrincipal user, CancellationToken ct)
    {
        if (!await access.Centers(user, tenant, true).AnyAsync(x => x.PublicId == center, ct)) return Results.NotFound();
        if(!LiveChannelManagement.Valid(input) || input.RowVersion is not null)return Results.BadRequest();
        await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
        if(await db.LiveChannelRows.CountAsync(x=>x.TenantId==tenant && x.CenterId==center,ct)>=200)
            return Results.Conflict("Channel limit reached.");
        var row=new LiveChannel{TenantId=tenant,CenterId=center,Status="Offline",ClassroomOnly=input.ClassroomOnly};
        LiveChannelManagement.Apply(row,input);
        db.LiveChannelRows.Add(row);
        await db.SaveChangesAsync(ct);await tx.CommitAsync(ct);
        return Results.Ok(new {row.Id,row.RowVersion});
    }

    private static async Task<IResult> AddSource(Guid tenant, Guid channel, LiveIngestManagement.SourceRequest input, StreamingDbContext db,
        TenantAccess access, ClaimsPrincipal user, CancellationToken ct)
    {
        return await LiveIngestManagement.CreateSource(tenant,channel,input,db,access,user,ct);
    }

    private static async Task<IResult> AddOutput(Guid tenant, Guid channel, LiveIngestManagement.OutputRequest input, StreamingDbContext db,
        TenantAccess access, ClaimsPrincipal user, CancellationToken ct)
    {
        return await LiveIngestManagement.CreateOutput(tenant,channel,input,db,access,user,ct);
    }

    private static async Task<IResult> AddSchedule(Guid tenant, Guid channel, LiveSchedule input, StreamingDbContext db,
        TenantAccess access, ClaimsPrincipal user, CancellationToken ct)
    {
        if (await Find(tenant, channel, db, access, user, true, ct) is null) return Results.NotFound();
        if (string.IsNullOrWhiteSpace(input.Title) || input.Title.Length > 200 || input.EndUtc <= input.StartUtc ||
            input.ContentId != null) return Results.BadRequest("Use a schedule without a content reference until catalog linking is enabled.");
        await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, ct);
        if (await db.LiveScheduleRows.AnyAsync(x => x.ChannelId == channel && x.StartUtc < input.EndUtc && x.EndUtc > input.StartUtc, ct))
            return Results.Conflict("Overlapping schedule.");
        input.Id = Guid.NewGuid(); input.ChannelId = channel; db.LiveScheduleRows.Add(input);
        await db.SaveChangesAsync(ct); await tx.CommitAsync(ct); return Results.Ok(new { input.Id });
    }

    private static async Task<IResult> Schedule(Guid tenant, Guid channel, StreamingDbContext db, TenantAccess access,
        ClaimsPrincipal user, CancellationToken ct, DateTimeOffset? from = null, DateTimeOffset? to = null)
    {
        var start = from ?? DateTimeOffset.UtcNow;
        var end = to ?? start.AddDays(1);
        if (end <= start || end - start > TimeSpan.FromDays(31)) return Results.BadRequest();
        if (await Find(tenant, channel, db, access, user, false, ct) is not { Enabled: true }) return Results.NotFound();
        return Results.Ok(await db.LiveScheduleRows.AsNoTracking().Where(x => x.ChannelId == channel && x.StartUtc < end && x.EndUtc > start)
            .OrderBy(x => x.StartUtc).Take(1000).ToListAsync(ct));
    }

    private static async Task<IResult> AddBreak(Guid tenant, Guid channel, LiveAdBreak input, StreamingDbContext db,
        TenantAccess access, ClaimsPrincipal user, CancellationToken ct)
    {
        if (await Find(tenant, channel, db, access, user, true, ct) is not { AllowAds: true }) return Results.NotFound();
        if (input.DurationSeconds is < 1 or > 600 || string.IsNullOrWhiteSpace(input.CueId) || input.CueId.Length > 100) return Results.BadRequest();
        var now=DateTimeOffset.UtcNow;
        if(input.StartUtc<now || input.StartUtc>now.AddDays(7))return Results.BadRequest();
        await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
        if(!await LiveFailover.LockAsync(db,tenant,channel,ct))return Results.Conflict();
        var end=input.StartUtc.AddSeconds(input.DurationSeconds);
        if(await db.LiveAdBreakRows.AnyAsync(x=>x.ChannelId==channel && (x.CueId==input.CueId ||
            x.Status=="Scheduled" && x.StartUtc<end && x.StartUtc.AddSeconds(x.DurationSeconds)>input.StartUtc),ct))return Results.Conflict();
        input.Id=Guid.NewGuid();input.ChannelId=channel;input.Status="Scheduled";db.LiveAdBreakRows.Add(input);
        await db.SaveChangesAsync(ct);await tx.CommitAsync(ct);return Results.Ok(new{input.Id});
    }

    private static async Task<IResult> AddHealth(Guid tenant, Guid channel, LiveHealth input, StreamingDbContext db,
        TenantAccess access, ClaimsPrincipal user, CancellationToken ct)
    {
        if (await Find(tenant, channel, db, access, user, true, ct) is null ||
            !await db.LiveSourceRows.AnyAsync(x => x.Id == input.SourceId && x.ChannelId == channel, ct)) return Results.NotFound();
        if (input.BitrateKbps is < 0 || input.LatencyMilliseconds is < 0 || input.DroppedFrames is < 0) return Results.BadRequest();
        input.Id = Guid.NewGuid(); input.ChannelId = channel; input.CheckedUtc = DateTimeOffset.UtcNow;
        db.LiveHealthRows.Add(input); await db.SaveChangesAsync(ct); return Results.NoContent();
    }
}
