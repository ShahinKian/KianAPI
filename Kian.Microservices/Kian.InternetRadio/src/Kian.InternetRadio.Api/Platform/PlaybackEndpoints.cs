using System.Security.Claims;
using Kian.InternetRadio.Api.Tenancy;
using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Api.Platform;

public static class PlaybackEndpoints
{
    public static void Map(WebApplication app)
    {
        var g = app.MapGroup("/api/v1/tenants/{tenant:guid}/playback").RequireAuthorization().RequireRateLimiting("tenant-api");
        g.MapPost("/centers/{center:guid}/contents/{content:guid}/sessions", Start);
        g.MapPut("/sessions/{session:guid}/progress", Progress);
        g.MapDelete("/sessions/{session:guid}", End);
    }

    private static long Uid(ClaimsPrincipal user) =>
        long.TryParse(user.FindFirst(ClaimTypes.NameIdentifier)?.Value, out var uid) ? uid : 0;

    private static Task<bool> Published(LibraryDbContext db, Guid tenant, Guid center, Guid content, DateTimeOffset now, CancellationToken ct) =>
        db.Publications.AnyAsync(p => p.TenantId == tenant && p.CenterId == center && p.ContentId == content && p.Enabled &&
            p.StartUtc <= now && (p.EndUtc == null || p.EndUtc > now), ct);

    private static async Task<IResult> Start(Guid tenant, Guid center, Guid content, LibraryDbContext db,
        TenantAccess access, ClaimsPrincipal user, CancellationToken ct)
    {
        var uid = Uid(user);
        if (uid <= 0 || !await access.Centers(user, tenant).AnyAsync(x => x.PublicId == center, ct)) return Results.NotFound();
        var now = DateTimeOffset.UtcNow;
        var item = await db.Contents.AsNoTracking().SingleOrDefaultAsync(x => x.TenantId == tenant &&
            x.Id == content && x.Status == "Published", ct);
        if (item is null || item.DurationMilliseconds is not (> 0 and <= 86400000) ||
            item.MediaKind is not ("Audio" or "Video") || !await Published(db, tenant, center, content, now, ct)) return Results.NotFound();
        await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, ct);
        if (await db.PlaybackSessions.CountAsync(x => x.TenantId == tenant && x.UserId == uid && x.EndedUtc == null && x.ExpiresUtc > now, ct) >= 3)
            return Results.Conflict("Concurrent session limit reached.");
        var row = new PlaybackSession { TenantId = tenant, CenterId = center, ContentId = content, UserId = uid,
            MediaKind = item.MediaKind, DurationSeconds = (int)Math.Ceiling(item.DurationMilliseconds.Value / 1000d),
            StartedUtc = now, LastSeenUtc = now, ExpiresUtc = now.AddMinutes(2) };
        db.PlaybackSessions.Add(row); await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
        return Results.Ok(new { row.Id, row.ExpiresUtc, row.DurationSeconds });
    }

    public sealed record ProgressRequest(int PositionSeconds);
    private static async Task<IResult> Progress(Guid tenant, Guid session, ProgressRequest input, LibraryDbContext db,
        TenantAccess access, ClaimsPrincipal user, CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow; var uid = Uid(user);
        var row = await db.PlaybackSessions.SingleOrDefaultAsync(x => x.TenantId == tenant && x.Id == session &&
            x.UserId == uid && x.EndedUtc == null && x.ExpiresUtc > now, ct);
        if (uid <= 0 || row is null || !await access.Centers(user, tenant).AnyAsync(x => x.PublicId == row.CenterId, ct) ||
            !await Published(db, tenant, row.CenterId, row.ContentId, now, ct) ||
            !await db.Contents.AnyAsync(x => x.TenantId == tenant && x.Id == row.ContentId && x.Status == "Published", ct)) return Results.NotFound();
        // This is a conservative continuous-play clock, not a proof of viewing.
        if (input.PositionSeconds < row.PositionSeconds || input.PositionSeconds > row.DurationSeconds ||
            input.PositionSeconds - row.PositionSeconds > (now - row.LastSeenUtc).TotalSeconds + 2 ||
            input.PositionSeconds > (now - row.StartedUtc).TotalSeconds + 2) return Results.BadRequest();
        row.PositionSeconds = input.PositionSeconds; row.LastSeenUtc = now; row.ExpiresUtc = now.AddMinutes(2);
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException) { return Results.Conflict(); }
        return Results.Ok(new { row.PositionSeconds, row.ExpiresUtc });
    }

    private static async Task<IResult> End(Guid tenant, Guid session, LibraryDbContext db, ClaimsPrincipal user, CancellationToken ct)
    {
        var uid = Uid(user);
        if (uid <= 0) return Results.Unauthorized();
        var count = await db.PlaybackSessions.Where(x => x.TenantId == tenant && x.Id == session && x.UserId == uid && x.EndedUtc == null)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.EndedUtc, (DateTimeOffset?)DateTimeOffset.UtcNow), ct);
        return count == 0 ? Results.NotFound() : Results.NoContent();
    }
}
