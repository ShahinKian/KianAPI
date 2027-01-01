using System.Security.Claims;
using Kian.InternetRadio.Api.Tenancy;
using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Api.Platform;

public static class BroadcastEndpoints
{
    public static void Map(WebApplication app)
    {
        var g = app.MapGroup("/api/v1/tenants/{tenant:guid}/broadcast").RequireAuthorization().RequireRateLimiting("tenant-api");
        g.MapPost("/channels/{channel:guid}/plans", CreatePlan);
        g.MapPost("/channels/{channel:guid}/ad-preview", PreviewAds);
        g.MapGet("/channels/{channel:guid}/plans", ListPlans);
        g.MapPut("/plans/{plan:guid}/slots", ReplaceSlots);
        g.MapPost("/plans/{plan:guid}/approve", Approve);
        g.MapPost("/plans/{plan:guid}/publish", Publish);
        g.MapGet("/plans/{plan:guid}/slots", GetSlots);
        g.MapPost("/plans/{plan:guid}/validate", ValidateDraft);
        g.MapGet("/channels/{channel:guid}/epg", Epg);
        g.MapGet("/channels/{channel:guid}/rundown", Rundown).RequireAuthorization("PlatformAdmin");
        g.MapPost("/plans/{plan:guid}/events", RecordEvent).RequireAuthorization("PlatformAdmin");
    }

    private static long Uid(ClaimsPrincipal user) =>
        long.TryParse(user.FindFirst(ClaimTypes.NameIdentifier)?.Value, System.Globalization.CultureInfo.InvariantCulture, out var uid) ? uid : 0;

    private static async Task<LiveChannel?> Channel(Guid tenant, Guid channel, StreamingDbContext db,
        TenantAccess access, ClaimsPrincipal user, bool owner, CancellationToken ct)
    {
        var row = await db.LiveChannelRows.AsNoTracking().SingleOrDefaultAsync(x => x.TenantId == tenant && x.Id == channel, ct);
        if (row is null || row.ClassroomOnly || !await access.Centers(user, tenant, owner).AnyAsync(x => x.PublicId == row.CenterId, ct)) return null;
        return row;
    }

    private static async Task<BroadcastPlan?> Plan(Guid tenant, Guid plan, StreamingDbContext db,
        TenantAccess access, ClaimsPrincipal user, CancellationToken ct, string? permission = null, TenantPermissionService? permissions = null)
    {
        var row = await db.BroadcastPlans.SingleOrDefaultAsync(x => x.TenantId == tenant && x.Id == plan, ct);
        if (row is null) return null;
        var channel = await Channel(tenant, row.ChannelId, db, access, user, permission is null, ct);
        if (channel is null || (permission is not null && (permissions is null || !await permissions.AllowsAsync(user, tenant, permission, channel.CenterId, ct)))) return null;
        return row;
    }

    public sealed record AdPreviewRequest(int NetSeconds, int BreakSeconds, int MaxBreaks, int AvailableSeconds);
    private static async Task<IResult> PreviewAds(Guid tenant, Guid channel, AdPreviewRequest input,
        StreamingDbContext db, TenantAccess access, ClaimsPrincipal user, HttpContext http, CancellationToken ct)
    {
        var ch = await Channel(tenant, channel, db, access, user, true, ct);
        if (ch is null) return Results.NotFound();
        if (input.NetSeconds is < 1 or > 86400 || input.BreakSeconds is < 1 or > 600 ||
            input.MaxBreaks is < 0 or > 100 || input.AvailableSeconds is < 1 or > 90000)
            return Results.BadRequest();
        var ads = http.RequestServices.GetService<AdvertisingDbContext>();
        if (ch.AllowAds && ads is null) return Results.StatusCode(503);
        var policy = ads is null ? null : await ads.AdvertisingPolicyRows.AsNoTracking().SingleOrDefaultAsync(
            x => x.TenantId == tenant && x.CenterId == ch.CenterId, ct);
        var enabled = ch.AllowAds && policy is { Enabled: true } && !string.Equals(policy.Mode, "AdFree", StringComparison.Ordinal);
        var plan = BroadcastAdPlanner.Create(input.NetSeconds, enabled ? policy!.MidRollSeconds : 0,
            input.BreakSeconds, enabled && policy!.PreRoll, enabled && policy!.PostRoll,
            enabled ? policy!.MinContentSeconds : 0, enabled ? input.MaxBreaks : 0);
        return Results.Ok(new { plan.NetSeconds, plan.ReservedAdSeconds, plan.GrossSeconds, plan.Segments,
            fits = plan.GrossSeconds <= input.AvailableSeconds,
            remainingSeconds = input.AvailableSeconds - plan.GrossSeconds });
    }

    public sealed record PlanRequest(DateOnly BroadcastDate);
    private static async Task<IResult> CreatePlan(Guid tenant, Guid channel, PlanRequest input, StreamingDbContext db,
        TenantAccess access, TenantPermissionService permissions, ClaimsPrincipal user, CancellationToken ct)
    {
        var ch = await Channel(tenant, channel, db, access, user, false, ct);
        if (ch is null || !await permissions.AllowsAsync(user, tenant, TenantPermissions.BroadcastEdit, ch.CenterId, ct)) return Results.NotFound();
        if (input.BroadcastDate < DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-2)) ||
            input.BroadcastDate > DateOnly.FromDateTime(DateTime.UtcNow.AddYears(1))) return Results.BadRequest();
        var zone = TimeZoneInfo.FindSystemTimeZoneById(ch.TimeZoneId);
        var local = input.BroadcastDate.ToDateTime(TimeOnly.MinValue, DateTimeKind.Unspecified);
        var next = local.AddDays(1);
        if (zone.IsInvalidTime(local) || zone.IsInvalidTime(next) || zone.IsAmbiguousTime(local) || zone.IsAmbiguousTime(next))
            return Results.BadRequest("Ambiguous broadcast-day boundary.");
        var start = new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(local, zone));
        var end = new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(next, zone));
        await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, ct);
        var revision = (await db.BroadcastPlans.Where(x => x.TenantId == tenant && x.ChannelId == channel &&
            x.BroadcastDate == input.BroadcastDate).MaxAsync(x => (int?)x.Revision, ct) ?? 0) + 1;
        var row = new BroadcastPlan { TenantId = tenant, ChannelId = channel, BroadcastDate = input.BroadcastDate,
            TimeZoneId = ch.TimeZoneId, StartUtc = start, EndUtc = end, Revision = revision, CreatedBy = Uid(user), CreatedUtc = DateTimeOffset.UtcNow };
        db.BroadcastPlans.Add(row); await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
        return Results.Ok(new { row.Id, row.Revision, row.StartUtc, row.EndUtc, row.RowVersion });
    }

    private static async Task<IResult> ListPlans(Guid tenant, Guid channel, DateOnly date, StreamingDbContext db,
        TenantAccess access, TenantPermissionService permissions, ClaimsPrincipal user, CancellationToken ct)
    {
        var ch = await Channel(tenant, channel, db, access, user, false, ct);
        if (ch is null || !(await permissions.AllowsAsync(user, tenant, TenantPermissions.BroadcastEdit, ch.CenterId, ct) ||
            await permissions.AllowsAsync(user, tenant, TenantPermissions.BroadcastApprove, ch.CenterId, ct) ||
            await permissions.AllowsAsync(user, tenant, TenantPermissions.BroadcastPublish, ch.CenterId, ct))) return Results.NotFound();
        return Results.Ok(await db.BroadcastPlans.AsNoTracking().Where(x => x.TenantId == tenant &&
            x.ChannelId == channel && x.BroadcastDate == date).OrderByDescending(x => x.Revision).Take(100).ToListAsync(ct));
    }

    public sealed record SlotRequest(string Title, string Kind, DateTimeOffset StartUtc, DateTimeOffset EndUtc,
        Guid? AssetId, Guid? SourceId, Guid? CreativeId, Guid? FallbackAssetId, long InPointMilliseconds, bool IsRepeat, bool AllowAds);
    public sealed record SlotsRequest(byte[] RowVersion, SlotRequest[] Slots);

    private static async Task<string?> ValidateSlots(BroadcastPlan plan, LiveChannel ch, IReadOnlyList<BroadcastSlot> slots,
        StreamingDbContext db, HttpContext http, bool complete, CancellationToken ct)
    {
        var cursor = plan.StartUtc;
        var media = http.RequestServices.GetService<MediaAssetDbContext>();
        var advertising = http.RequestServices.GetService<AdvertisingDbContext>();
        var library = http.RequestServices.GetService<LibraryDbContext>();
        foreach (var s in slots.OrderBy(x => x.StartUtc))
        {
            if (s.StartUtc < cursor || s.EndUtc <= s.StartUtc || s.EndUtc > plan.EndUtc ||
                s.StartUtc < plan.StartUtc || (complete && s.StartUtc != cursor)) return "Overlap, gap or invalid slot time.";
            cursor = s.EndUtc;
            if (string.IsNullOrWhiteSpace(s.Title) || s.Title.Length > 300 || s.InPointMilliseconds < 0 ||
                (s.AllowAds && !ch.AllowAds)) return "Invalid slot metadata.";
            var recorded = s.Kind is "Recorded" or "Music" or "Jingle" or "Filler";
            if (!(recorded || s.Kind is "Live" or "Advertisement" or "AdBreak")) return "Unknown slot kind.";
            if (recorded != s.AssetId.HasValue || (string.Equals(s.Kind, "Live", StringComparison.Ordinal)) != s.SourceId.HasValue ||
                (string.Equals(s.Kind, "Advertisement", StringComparison.Ordinal)) != s.CreativeId.HasValue ||
                (s.Kind is "Live" or "AdBreak") && !s.FallbackAssetId.HasValue) return "Invalid source combination.";
            if (!recorded && s.InPointMilliseconds != 0) return "Invalid in-point.";
            if (s.SourceId is Guid source && !await db.LiveSourceRows.AnyAsync(x => x.Id == source && x.ChannelId == ch.Id && x.Enabled, ct))
                return "Invalid live source.";
            var mediaError=await ValidateSlotMediaAsync(plan,ch,s,media,library,ct);
            if(mediaError is not null)return mediaError;
            if (s.Kind is "Advertisement" or "AdBreak" && !ch.AllowAds) return "Advertising disabled.";
            if (s.CreativeId is Guid creative)
            {
                if (advertising is null) return "Advertising database unavailable.";
                var exists = await (from a in advertising.AdCreativeRows join c in advertising.AdCampaignRows on a.CampaignId equals c.Id
                    where a.Id == creative && a.Active && a.Approved && c.Active && c.Approved &&
                    c.OwnerTenantId == plan.TenantId && c.StartUtc <= s.StartUtc && c.EndUtc >= s.EndUtc &&
                    a.MediaKind == ch.MediaKind && a.DurationSeconds == (int)(s.EndUtc-s.StartUtc).TotalSeconds
                    select a.Id).AnyAsync(ct);
                if (!exists) return "Invalid scheduled advertisement.";
            }
        }
        if (complete && (slots.Count == 0 || cursor != plan.EndUtc)) return "Full broadcast day must be covered.";
        return null;
    }

    private static async Task<IResult> ReplaceSlots(Guid tenant, Guid plan, SlotsRequest input, StreamingDbContext db,
        TenantAccess access, ClaimsPrincipal user, HttpContext http, TenantPermissionService permissions, CancellationToken ct)
    {
        if (input.Slots is null || input.Slots.Length > 2000 || input.Slots.Any(s=>s is null) || input.RowVersion is not {Length:8}) return Results.BadRequest();
        var row = await Plan(tenant, plan, db, access, user, ct, TenantPermissions.BroadcastEdit, permissions);
        if (row is null) return Results.NotFound();
        if (!string.Equals(row.Status, "Draft", StringComparison.Ordinal) || !row.RowVersion.SequenceEqual(input.RowVersion)) return Results.Conflict();
        var ch = await Channel(tenant, row.ChannelId, db, access, user, false, ct);
        if (ch is null) return Results.NotFound();
        var slots = input.Slots.Select(s => new BroadcastSlot { PlanId = plan, Title = s.Title, Kind = s.Kind,
            StartUtc = s.StartUtc.ToUniversalTime(), EndUtc = s.EndUtc.ToUniversalTime(), AssetId = s.AssetId,
            SourceId = s.SourceId, CreativeId = s.CreativeId, FallbackAssetId = s.FallbackAssetId,
            InPointMilliseconds = s.InPointMilliseconds, IsRepeat = s.IsRepeat, AllowAds = s.AllowAds }).ToArray();
        var error = await ValidateSlots(row, ch, slots, db, http, false, ct);
        if (error is not null) return Results.BadRequest(error);
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        db.Entry(row).Property(x => x.Status).IsModified = true;
        try
        {
            await db.SaveChangesAsync(ct);
            await db.BroadcastSlots.Where(x => x.PlanId == plan).ExecuteDeleteAsync(ct);
            await db.BroadcastSlots.AddRangeAsync(slots,ct); await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
        }
        catch (DbUpdateConcurrencyException) { return Results.Conflict(); }
        return Results.Ok(new { row.RowVersion });
    }

    private static async Task<IResult> ValidateDraft(Guid tenant,Guid plan,StreamingDbContext db,TenantAccess access,
        ClaimsPrincipal user,HttpContext http,TenantPermissionService permissions,CancellationToken ct)
    {
        http.Response.Headers.CacheControl="private, no-store";
        var row=await Plan(tenant,plan,db,access,user,ct,TenantPermissions.BroadcastEdit,permissions);
        if(row is null)return Results.NotFound();
        var ch=await Channel(tenant,row.ChannelId,db,access,user,false,ct);
        if(ch is null)return Results.NotFound();
        var slots=await db.BroadcastSlots.AsNoTracking().Where(x=>x.PlanId==plan).OrderBy(x=>x.StartUtc).Take(2001).ToListAsync(ct);
        var error=slots.Count>2000?"Slot limit exceeded.":await ValidateSlots(row,ch,slots,db,http,true,ct);
        return Results.Ok(new{valid=error is null,error,row.RowVersion,row.Status,slotCount=slots.Count,
            scheduledOnly=true,runtimeVerified=false});
    }

    private static async Task<IResult> Approve(Guid tenant, Guid plan, StreamingDbContext db, TenantAccess access,
        ClaimsPrincipal user, HttpContext http, TenantPermissionService permissions, CancellationToken ct)
    {
        var row = await Plan(tenant, plan, db, access, user, ct, TenantPermissions.BroadcastApprove, permissions);
        if (row is null) return Results.NotFound();
        if (!string.Equals(row.Status, "Draft", StringComparison.Ordinal)) return Results.Conflict();
        var ch = await Channel(tenant, row.ChannelId, db, access, user, false, ct);
        if (ch is null) return Results.NotFound();
        var slots = await db.BroadcastSlots.AsNoTracking().Where(x => x.PlanId == plan).ToListAsync(ct);
        var error = await ValidateSlots(row, ch, slots, db, http, true, ct);
        if (error is not null) return Results.BadRequest(error);
        row.Status = "Approved"; row.ApprovedBy = Uid(user); row.ApprovedUtc = DateTimeOffset.UtcNow;
        try { await db.SaveChangesAsync(ct); } catch (DbUpdateConcurrencyException) { return Results.Conflict(); }
        return Results.NoContent();
    }

    private static async Task<IResult> Publish(Guid tenant, Guid plan, StreamingDbContext db, TenantAccess access,
        ClaimsPrincipal user, HttpContext http, TenantPermissionService permissions, CancellationToken ct)
    {
        var row = await Plan(tenant, plan, db, access, user, ct, TenantPermissions.BroadcastPublish, permissions);
        if (row is null) return Results.NotFound();
        if (!string.Equals(row.Status, "Approved", StringComparison.Ordinal) || row.EndUtc <= DateTimeOffset.UtcNow) return Results.Conflict();
        var ch = await Channel(tenant, row.ChannelId, db, access, user, false, ct);
        if (ch is not { Enabled: true }) return Results.NotFound();
        var slots = await db.BroadcastSlots.AsNoTracking().Where(x => x.PlanId == plan).ToListAsync(ct);
        var error = await ValidateSlots(row, ch, slots, db, http, true, ct);
        if (error is not null) return Results.BadRequest(error);
        await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, ct);
        await db.BroadcastPlans.Where(x => x.TenantId == tenant && x.ChannelId == row.ChannelId &&
            x.BroadcastDate == row.BroadcastDate && x.Status == "Published").ExecuteUpdateAsync(s => s.SetProperty(x => x.Status, "Superseded"), ct);
        row.Status = "Published";
        try { await db.SaveChangesAsync(ct); await tx.CommitAsync(ct); }
        catch (DbUpdateConcurrencyException) { return Results.Conflict(); }
        return Results.NoContent();
    }

    private static async Task<IResult> GetSlots(Guid tenant, Guid plan, StreamingDbContext db, TenantAccess access,
        TenantPermissionService permissions, ClaimsPrincipal user, CancellationToken ct)
    {
        var row = await Plan(tenant, plan, db, access, user, ct, TenantPermissions.BroadcastEdit, permissions)
            ?? await Plan(tenant, plan, db, access, user, ct, TenantPermissions.BroadcastApprove, permissions)
            ?? await Plan(tenant, plan, db, access, user, ct, TenantPermissions.BroadcastPublish, permissions);
        if (row is null) return Results.NotFound();
        var slots = await db.BroadcastSlots.AsNoTracking().Where(x => x.PlanId == plan)
            .OrderBy(x => x.StartUtc).Take(2000).ToListAsync(ct);
        return Results.Ok(new { row.Id, row.Revision, row.Status, row.RowVersion, slots });
    }

    private static async Task<IResult> Epg(Guid tenant, Guid channel, DateOnly date, StreamingDbContext db,
        TenantAccess access, ClaimsPrincipal user, CancellationToken ct)
    {
        if (await Channel(tenant, channel, db, access, user, false, ct) is not { Enabled: true }) return Results.NotFound();
        var now = DateTimeOffset.UtcNow;
        var slots = from s in db.BroadcastSlots.AsNoTracking() join p in db.BroadcastPlans on s.PlanId equals p.Id
                    where p.TenantId == tenant && p.ChannelId == channel && p.BroadcastDate == date && p.Status == "Published"
                    orderby s.StartUtc select new { s.Id, s.Title, s.Kind, s.StartUtc, s.EndUtc, s.IsRepeat,
                        onAirScheduled = s.StartUtc <= now && s.EndUtc > now };
        return Results.Ok(await slots.ToListAsync(ct));
    }

    private static async Task<IResult> Rundown(Guid tenant, Guid channel, StreamingDbContext db,
        TenantAccess access, ClaimsPrincipal user, CancellationToken ct)
    {
        if (await Channel(tenant, channel, db, access, user, true, ct) is not { Enabled: true }) return Results.NotFound();
        var now = DateTimeOffset.UtcNow;
        var plans = db.BroadcastPlans.Where(x => x.TenantId == tenant && x.ChannelId == channel && x.Status == "Published");
        return Results.Ok(await db.BroadcastSlots.AsNoTracking().Where(x => plans.Any(p => p.Id == x.PlanId) &&
            x.EndUtc > now && x.StartUtc < now.AddHours(2)).OrderBy(x => x.StartUtc).Take(200).ToListAsync(ct));
    }

    public sealed record ExecutionRequest(Guid EventId, Guid SlotId, string Type, DateTimeOffset ActualUtc, string Detail);
    private static async Task<IResult> RecordEvent(Guid tenant, Guid plan, ExecutionRequest input, StreamingDbContext db,
        TenantAccess access, ClaimsPrincipal user, CancellationToken ct)
    {
        var row = await Plan(tenant, plan, db, access, user, ct);
        if (row is null || row.Status is not ("Published" or "Superseded")) return Results.NotFound();
        if (input.EventId == Guid.Empty || input.Type is not ("Started" or "Ended" or "Failed" or "Fallback" or "Skipped") ||
            input.Detail is null || input.Detail.Length > 1000 || input.ActualUtc > DateTimeOffset.UtcNow.AddMinutes(1) ||
            !await db.BroadcastSlots.AnyAsync(x => x.PlanId == plan && x.Id == input.SlotId, ct)) return Results.BadRequest();
        await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, ct);
        var old = await db.BroadcastExecutions.AsNoTracking().SingleOrDefaultAsync(x => x.EventId == input.EventId, ct);
        if (old is not null) return old.PlanId == plan && old.SlotId == input.SlotId && string.Equals(old.EventType, input.Type, StringComparison.Ordinal) ? Results.NoContent() : Results.Conflict();
        db.BroadcastExecutions.Add(new BroadcastExecution { PlanId = plan, SlotId = input.SlotId, EventId = input.EventId,
            EventType = input.Type, ActualUtc = input.ActualUtc.ToUniversalTime(), RecordedUtc = DateTimeOffset.UtcNow,
            Detail = input.Detail, RecordedBy = Uid(user) });
        await db.SaveChangesAsync(ct); await tx.CommitAsync(ct); return Results.NoContent();
    }

    private static async Task<string?> ValidateSlotMediaAsync(BroadcastPlan plan,LiveChannel ch,BroadcastSlot s,MediaAssetDbContext? media,LibraryDbContext? library,CancellationToken ct)
    {
        foreach (var id in new[] { s.AssetId, s.FallbackAssetId }.OfType<Guid>())
        {
            if (media is null || library is null) return "Media/library database unavailable.";
            var asset = await media.Assets.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id && x.TenantId == plan.TenantId &&
                x.Status == "Ready", ct);
            if (asset is null || !asset.ContentType.StartsWith(string.Equals(ch.MediaKind, "Audio", StringComparison.Ordinal) ? "audio/" : "video/", StringComparison.Ordinal))
                return "Media unavailable or incompatible.";
            if (!await library.Contents.AnyAsync(c=>c.TenantId==plan.TenantId && c.Id==asset.ContentId && !c.ClassroomPrivate && c.Status=="Published",ct) ||
                await library.RegionalRights.AnyAsync(g=>g.TenantId==plan.TenantId && g.ContentId==asset.ContentId,ct) || !await library.Rights.AnyAsync(r => r.TenantId == plan.TenantId && r.ContentId == asset.ContentId &&
                r.AllowLinear && r.ValidFromUtc <= s.StartUtc && (r.ValidUntilUtc == null || r.ValidUntilUtc >= s.EndUtc) &&
                (!s.AllowAds || r.AllowAdvertising),ct)) return "Media rights do not cover the broadcast slot.";
            var duration = asset.DurationMilliseconds;
            if (duration is null || duration <= 0 || (id == s.AssetId && s.InPointMilliseconds + (s.EndUtc-s.StartUtc).TotalMilliseconds > duration.Value))
                return "Media duration unavailable or too short.";
        }
        return null;
    }
}
