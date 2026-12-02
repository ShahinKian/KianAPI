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
        CancellationToken ct, int page = 1, int size = 25)
    {
        if (page is < 1 or > 100000 || size is < 1 or > 100) return Results.BadRequest();
        if (!await access.Companies(user).AnyAsync(x => x.PublicId == tenant, ct)) return Results.NotFound();
        var centers = await access.Centers(user, tenant).Select(x => x.PublicId).ToListAsync(ct);
        return Results.Ok(await db.LiveChannelRows.AsNoTracking().Where(x => x.TenantId == tenant && centers.Contains(x.CenterId) && x.Enabled)
            .OrderBy(x => x.Id).Skip((page-1)*size).Take(size).Select(x => new { x.Id, x.Title, x.Description, x.MediaKind,
                x.Status, x.AllowAds, x.DvrSeconds, x.CatchupEnabled }).ToListAsync(ct));
    }

    private static async Task<IResult> Create(Guid tenant, Guid center, LiveChannel input, StreamingDbContext db,
        TenantAccess access, ClaimsPrincipal user, CancellationToken ct)
    {
        if (!await access.Centers(user, tenant, true).AnyAsync(x => x.PublicId == center, ct)) return Results.NotFound();
        if (string.IsNullOrWhiteSpace(input.Title) || input.Title.Length > 200 || input.Description is null || input.Description.Length > 2000 ||
            input.MediaKind is not ("Audio" or "Video") || input.DvrSeconds is < 0 or > 604800 || input.MaxConcurrentViewers is <= 0 ||
            string.IsNullOrWhiteSpace(input.TimeZoneId) || input.TimeZoneId.Length > 100 || input.PosterKey is null || input.PosterKey.Length > 500)
            return Results.BadRequest();
        try { _ = TimeZoneInfo.FindSystemTimeZoneById(input.TimeZoneId); }
        catch (TimeZoneNotFoundException) { return Results.BadRequest("Unknown time zone."); }
        catch (InvalidTimeZoneException) { return Results.BadRequest("Invalid time zone."); }
        input.Id = Guid.NewGuid(); input.TenantId = tenant; input.CenterId = center; input.Status = "Offline";
        db.LiveChannelRows.Add(input); await db.SaveChangesAsync(ct); return Results.Ok(new { input.Id });
    }

    private static async Task<IResult> AddSource(Guid tenant, Guid channel, LiveSource input, StreamingDbContext db,
        TenantAccess access, ClaimsPrincipal user, CancellationToken ct)
    {
        if (await Find(tenant, channel, db, access, user, true, ct) is null) return Results.NotFound();
        if (input.Protocol is not ("RTMP" or "SRT" or "HLS" or "RTSP" or "Icecast") ||
            string.IsNullOrWhiteSpace(input.EndpointRef) || input.EndpointRef.Length > 500 ||
            input.SecretRef is null || input.SecretRef.Length > 200 || input.Priority < 0) return Results.BadRequest();
        input.Id = Guid.NewGuid(); input.ChannelId = channel; db.LiveSourceRows.Add(input);
        await db.SaveChangesAsync(ct); return Results.Ok(new { input.Id });
    }

    private static async Task<IResult> AddOutput(Guid tenant, Guid channel, LiveOutput input, StreamingDbContext db,
        TenantAccess access, ClaimsPrincipal user, CancellationToken ct)
    {
        if (await Find(tenant, channel, db, access, user, true, ct) is null) return Results.NotFound();
        if (input.Protocol is not ("HLS" or "DASH" or "WebRTC" or "Icecast") || string.IsNullOrWhiteSpace(input.PlaybackKey) ||
            input.PlaybackKey.Length > 500 || input.Width is <= 0 || input.Height is <= 0 || input.BitrateKbps is <= 0) return Results.BadRequest();
        input.Id = Guid.NewGuid(); input.ChannelId = channel; db.LiveOutputRows.Add(input);
        await db.SaveChangesAsync(ct); return Results.Ok(new { input.Id });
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
        input.Id = Guid.NewGuid(); input.ChannelId = channel; input.Status = "Scheduled"; db.LiveAdBreakRows.Add(input);
        await db.SaveChangesAsync(ct); return Results.Ok(new { input.Id });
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
