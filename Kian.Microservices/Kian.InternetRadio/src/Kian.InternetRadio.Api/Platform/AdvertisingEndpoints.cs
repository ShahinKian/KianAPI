using System.Security.Claims;
using Kian.InternetRadio.Api.Tenancy;
using Kian.InternetRadio.DataAccess.Context;
using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Api.Platform;

public static class AdvertisingEndpoints
{
    private static bool ValidPlacement(string value) => value is "Pre" or "Mid" or "Post" or "Banner" or "Overlay" or "Pause" or "Live";
    private static long UserId(ClaimsPrincipal user) => long.Parse(user.FindFirst(ClaimTypes.NameIdentifier)!.Value,
        System.Globalization.CultureInfo.InvariantCulture);

    public static void Map(WebApplication app)
    {
        var root = app.MapGroup("/api/v1/tenants/{tenant:guid}/advertising").RequireAuthorization().RequireRateLimiting("tenant-api");
        root.MapPut("/centers/{center:guid}/policy", SetPolicy).RequireAuthorization("PlatformAdmin");
        root.MapGet("/centers/{center:guid}/policy", GetPolicy);
        root.MapPost("/centers/{center:guid}/decision", Decide);
        root.MapPost("/events/{delivery:guid}", RecordEvent);
        OnDemandAdDelivery.Map(root);
        root.MapPost("/advertisers", CreateAdvertiser);
        root.MapPost("/campaigns", CreateCampaign);
        root.MapGet("/campaigns", ListCampaigns);
        root.MapGet("/advertisers", ListAdvertisers);
        root.MapGet("/categories", ListCategories);
        root.MapGet("/campaigns/{campaign:guid}/details", CampaignDetails);
        root.MapPost("/campaigns/{campaign:guid}/deactivate", DeactivateCampaign);
        root.MapPost("/creatives/{creative:guid}/deactivate", DeactivateCreative);
        root.MapPost("/campaigns/{campaign:guid}/creatives", CreateCreative);
        root.MapPost("/campaigns/{campaign:guid}/targets", CreateTarget);
        root.MapPost("/campaigns/{campaign:guid}/approve", ApproveCampaign).RequireAuthorization("PlatformAdmin");
        root.MapPost("/creatives/{creative:guid}/approve", ApproveCreative).RequireAuthorization("PlatformAdmin");
        root.MapPost("/categories", CreateCategory).RequireAuthorization("PlatformAdmin");
        root.MapPost("/centers/{center:guid}/categories", MapCategory).RequireAuthorization("PlatformAdmin");
        root.MapPost("/exclusivity", CreateExclusivity).RequireAuthorization("PlatformAdmin");
        root.MapPost("/contracts", CreateContract).RequireAuthorization("PlatformAdmin");
        root.MapPost("/production-orders", CreateProductionOrder);
        root.MapGet("/campaigns/{campaign:guid}/statistics", Statistics);
        root.MapGet("/centers/{center:guid}/break-plan", BreakPlan);
    }

    private static Task<bool> CenterAllowed(TenantAccess access, ClaimsPrincipal user, Guid tenant, Guid center, CancellationToken ct) =>
        access.Centers(user, tenant).AnyAsync(x => x.PublicId == center, ct);
    private static Task<bool> Owner(TenantAccess access, ClaimsPrincipal user, Guid tenant, CancellationToken ct) =>
        access.Companies(user, true).AnyAsync(x => x.PublicId == tenant, ct);

    private static async Task<IResult> SetPolicy(Guid tenant, Guid center, AdvertisingPolicy input, AdvertisingDbContext db,
        TenantAccess access, ClaimsPrincipal user, CancellationToken ct)
    {
        if (!await CenterAllowed(access, user, tenant, center, ct)) return Results.NotFound();
        if (input.Mode is not ("PlatformExclusive" or "TenantExclusive" or "Shared" or "PlatformPriority" or "TenantPriority" or "AdFree") ||
            input.PlatformShare is < 0 or > 100 || input.MidRollSeconds is < 0 or > 86400 ||
            input.MinContentSeconds < 0 || input.MaxAdsPerBreak != 1 || input.MaxAdSeconds is < 1 or > 300 ||
            input.FrequencyCap is < 0 or > 10000) return Results.BadRequest();
        if (input.MidRollSeconds is > 0 and < 60) return Results.BadRequest();
        var old = await db.AdvertisingPolicyRows.SingleOrDefaultAsync(x => x.TenantId == tenant && x.CenterId == center, ct);
        if (old is null)
        {
            input.Id = Guid.NewGuid(); input.TenantId = tenant; input.CenterId = center;
            db.AdvertisingPolicyRows.Add(input);
        }
        else
        {
            input.Id = old.Id; input.TenantId = tenant; input.CenterId = center;
            db.Entry(old).CurrentValues.SetValues(input);
        }
        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }

    private static async Task<IResult> GetPolicy(Guid tenant, Guid center, AdvertisingDbContext db, TenantAccess access,
        ClaimsPrincipal user, CancellationToken ct)
    {
        if (!await CenterAllowed(access, user, tenant, center, ct)) return Results.NotFound();
        return Results.Ok(await db.AdvertisingPolicyRows.AsNoTracking().SingleOrDefaultAsync(x => x.TenantId == tenant && x.CenterId == center, ct));
    }

    private static async Task<IResult> Decide(Guid tenant, Guid center, AdRequest request, TenantAccess access, RadioDbContext radio,
        AdDecisionService decision, ClaimsPrincipal user, HttpContext http, CancellationToken ct)
    {
        if (request.SessionId == Guid.Empty || string.IsNullOrWhiteSpace(request.BreakKey) || request.BreakKey.Length > 100 ||
            !ValidPlacement(request.Placement) || string.Equals(request.Placement, "Live", StringComparison.Ordinal) || request.MediaKind is not ("Audio" or "Video" or "Image")) return Results.BadRequest();
        var centers = access.Centers(user, tenant).Where(x => x.PublicId == center);
        if (!await centers.AnyAsync(ct)) return Results.NotFound();
        var library = http.RequestServices.GetService<LibraryDbContext>();
        if (library is null) return Results.StatusCode(503);
        var uid = UserId(user);
        var now = DateTimeOffset.UtcNow;
        var session = await library.PlaybackSessions.AsNoTracking().SingleOrDefaultAsync(x => x.TenantId == tenant &&
            x.CenterId == center && x.Id == request.SessionId && x.UserId == uid && x.EndedUtc == null && x.ExpiresUtc > now, ct);
        if (session is null || session.ContentId != request.ContentId || !string.Equals(session.MediaKind, request.MediaKind, StringComparison.Ordinal)) return Results.NotFound();
        if (!await library.Publications.AnyAsync(p => p.TenantId == tenant && p.CenterId == center &&
            p.ContentId == session.ContentId && p.Enabled && p.StartUtc <= now && (p.EndUtc == null || p.EndUtc > now), ct) ||
            !await library.Contents.AnyAsync(x => x.TenantId == tenant && x.Id == session.ContentId && x.Status == "Published", ct))
            return Results.NotFound();
        if (!await PlaybackAccess.IsPublishedAsync(library,tenant,center,session.ContentId,now,ct) ||
            !await library.Rights.AnyAsync(r => r.TenantId==tenant && r.ContentId==session.ContentId && r.AllowAdvertising,ct))
            return Results.NoContent();
        if (string.Equals(request.Placement, "Pre", StringComparison.Ordinal) && (!string.Equals(request.BreakKey, "pre", StringComparison.Ordinal) || session.PositionSeconds > 5) ||
            string.Equals(request.Placement, "Post", StringComparison.Ordinal) && (!string.Equals(request.BreakKey, "post", StringComparison.Ordinal) || session.PositionSeconds < session.DurationSeconds - 2))
            return Results.BadRequest();
        if (string.Equals(request.Placement, "Mid", StringComparison.Ordinal) && (!request.BreakKey.StartsWith("mid-", StringComparison.Ordinal) ||
            !int.TryParse(request.BreakKey.AsSpan(4), System.Globalization.CultureInfo.InvariantCulture, out var offset) || offset > session.PositionSeconds ||
            session.PositionSeconds - offset > 15)) return Results.BadRequest();
        if (request.Placement is not ("Pre" or "Mid" or "Post")) return Results.BadRequest("Unsupported session placement.");
        request = request with { ContentDurationSeconds = session.DurationSeconds, MaximumAdSeconds = 300 };
        var result = await decision.SelectAsync(tenant, center, UserId(user), request, ct);
        return result is null ? Results.NoContent() : Results.Ok(result);
    }

    public sealed record EventRequest(string Type, int PositionSeconds);
    private static async Task<IResult> RecordEvent(Guid tenant, Guid delivery, EventRequest request, AdvertisingDbContext db,
        TenantAccess access, ClaimsPrincipal user, CancellationToken ct)
    {
        if (request.Type is not ("Start" or "Complete" or "Skip" or "Click" or "Quartile25" or "Quartile50" or "Quartile75") ||
            request.PositionSeconds < 0) return Results.BadRequest();
        var uid = UserId(user);
        var issued = await db.AdDeliveryRows.AsNoTracking().SingleOrDefaultAsync(x => x.Id == delivery && x.TenantId == tenant &&
            x.UserId == uid && x.ExpiresUtc > DateTimeOffset.UtcNow, ct);
        if (issued is null || string.Equals(issued.Placement, "Live", StringComparison.Ordinal) || !await CenterAllowed(access, user, tenant, issued.CenterId, ct)) return Results.NotFound();
        await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, ct);
        if (!await db.AdPlaybackEventRows.AnyAsync(x => x.DeliveryId == delivery && x.EventType == request.Type, ct))
        {
            db.AdPlaybackEventRows.Add(new AdPlaybackEvent { DeliveryId = delivery, EventType = request.Type,
                PositionSeconds = request.PositionSeconds, CreatedUtc = DateTimeOffset.UtcNow });
            await db.SaveChangesAsync(ct);
        }
        await tx.CommitAsync(ct);
        return Results.NoContent();
    }

    private static async Task<IResult> CreateAdvertiser(Guid tenant, Advertiser input, AdvertisingDbContext db,
        TenantAccess access, ClaimsPrincipal user, CancellationToken ct)
    {
        if (!await Owner(access, user, tenant, ct)) return Results.NotFound();
        if (string.IsNullOrWhiteSpace(input.Name) || input.Name.Length > 200 || input.Industry is null || input.Industry.Length > 100)
            return Results.BadRequest();
        input.Id = Guid.NewGuid(); input.OwnerTenantId = user.IsInRole("Admin") && input.OwnerTenantId == null ? null : tenant;
        input.Active = true; db.AdvertiserRows.Add(input); await db.SaveChangesAsync(ct);
        return Results.Ok(new { input.Id });
    }

    private static async Task<IResult> CreateCampaign(Guid tenant, AdCampaign input, AdvertisingDbContext db,
        TenantAccess access, ClaimsPrincipal user, CancellationToken ct)
    {
        if (!await Owner(access, user, tenant, ct)) return Results.NotFound();
        var advertiser = await db.AdvertiserRows.AsNoTracking().SingleOrDefaultAsync(x => x.Id == input.AdvertiserId &&
            (x.OwnerTenantId == tenant || (user.IsInRole("Admin") && x.OwnerTenantId == null)) && x.Active, ct);
        if (advertiser is null) return Results.NotFound();
        if (string.IsNullOrWhiteSpace(input.Name) || input.Name.Length > 200 || input.EndUtc <= input.StartUtc ||
            input.Weight is < 1 or > 1000 || input.Priority is < 0 or > 1000 || input.MaxImpressions is <= 0 ||
            input.Budget is < 0 || input.UnitPrice < 0 || input.Currency is null || input.Currency.Length != 3 ||
            input.PricingModel is not ("CPM" or "CPC" or "CPV" or "CPCV" or "Fixed")) return Results.BadRequest();
        input.Id = Guid.NewGuid(); input.OwnerTenantId = advertiser.OwnerTenantId; input.Approved = false;
        input.Active = true; db.AdCampaignRows.Add(input); await db.SaveChangesAsync(ct);
        return Results.Ok(new { input.Id });
    }

    private static async Task<IResult> ListCampaigns(Guid tenant, AdvertisingDbContext db, TenantAccess access,
        ClaimsPrincipal user, CancellationToken ct, int page = 1, int size = 25)
    {
        if (page is < 1 or > 100000 || size is < 1 or > 100) return Results.BadRequest();
        if (!await Owner(access, user, tenant, ct)) return Results.NotFound();
        return Results.Ok(await db.AdCampaignRows.AsNoTracking().Where(x => x.OwnerTenantId == tenant ||
            (user.IsInRole("Admin") && x.OwnerTenantId == null)).OrderBy(x => x.Id).Skip((page-1)*size).Take(size).ToListAsync(ct));
    }

    private static async Task<IResult> ListAdvertisers(Guid tenant, AdvertisingDbContext db,TenantAccess access,ClaimsPrincipal user,HttpContext http,CancellationToken ct,int page=1,int size=25)
    {
        http.Response.Headers.CacheControl="private, no-store";
        if(!await Owner(access,user,tenant,ct))return Results.NotFound();
        if(page is <1 or >1000||size is <1 or >100)return Results.BadRequest();
        var items=await db.AdvertiserRows.AsNoTracking().Where(x=>x.OwnerTenantId==tenant||(user.IsInRole("Admin")&&x.OwnerTenantId==null))
            .OrderBy(x=>x.Name).ThenBy(x=>x.Id).Skip((page-1)*size).Take(size).Select(x=>new{x.Id,x.Name,x.Industry,x.Active,platformOwned=x.OwnerTenantId==null}).ToListAsync(ct);
        return Results.Ok(new{items,page,size});
    }
    private static async Task<IResult> ListCategories(Guid tenant,AdvertisingDbContext db,TenantAccess access,ClaimsPrincipal user,HttpContext http,CancellationToken ct,int page=1,int size=25)
    {
        http.Response.Headers.CacheControl="private, no-store";
        if(!await Owner(access,user,tenant,ct))return Results.NotFound();
        if(page is <1 or >1000||size is <1 or >100)return Results.BadRequest();
        var items=await db.AdCategoryRows.AsNoTracking().Where(x=>x.Active).OrderBy(x=>x.Name).ThenBy(x=>x.Id)
            .Skip((page-1)*size).Take(size).Select(x=>new{x.Id,x.ParentId,x.Name}).ToListAsync(ct);
        return Results.Ok(new{items,page,size});
    }
    private static async Task<IResult> CampaignDetails(Guid tenant,Guid campaign,AdvertisingDbContext db,TenantAccess access,ClaimsPrincipal user,HttpContext http,CancellationToken ct)
    {
        http.Response.Headers.CacheControl="private, no-store";
        if(!await Owner(access,user,tenant,ct))return Results.NotFound();
        var row=await db.AdCampaignRows.AsNoTracking().SingleOrDefaultAsync(x=>x.Id==campaign&&(x.OwnerTenantId==tenant||(user.IsInRole("Admin")&&x.OwnerTenantId==null)),ct);
        if(row is null)return Results.NotFound();
        var creatives=await db.AdCreativeRows.AsNoTracking().Where(x=>x.CampaignId==campaign).OrderBy(x=>x.Id).Take(101)
            .Select(x=>new{x.Id,x.Name,x.MediaKind,x.DurationSeconds,x.Approved,x.Active}).ToListAsync(ct);
        var targets=await db.AdTargetRows.AsNoTracking().Where(x=>x.CampaignId==campaign&&x.TenantId==tenant).OrderBy(x=>x.Id).Take(101)
            .Select(x=>new{x.Id,x.CenterId,x.CategoryId,x.Placement,x.Excluded}).ToListAsync(ct);
        return Results.Ok(new{campaign=row,creatives=creatives.Take(100),targets=targets.Take(100),creativesTruncated=creatives.Count>100,targetsTruncated=targets.Count>100});
    }
    private static async Task<IResult> DeactivateCampaign(Guid tenant,Guid campaign,AdvertisingDbContext db,TenantAccess access,ClaimsPrincipal user,CancellationToken ct)
    {
        if(!await Owner(access,user,tenant,ct))return Results.NotFound();
        var query=db.AdCampaignRows.Where(x=>x.Id==campaign&&x.OwnerTenantId==tenant);
        if(!await query.AnyAsync(ct))return Results.NotFound();
        await query.Where(x=>x.Active).ExecuteUpdateAsync(s=>s.SetProperty(x=>x.Active,false),ct);
        return Results.NoContent();
    }
    private static async Task<IResult> DeactivateCreative(Guid tenant,Guid creative,AdvertisingDbContext db,TenantAccess access,ClaimsPrincipal user,CancellationToken ct)
    {
        if(!await Owner(access,user,tenant,ct))return Results.NotFound();
        var query=db.AdCreativeRows.Where(x=>x.Id==creative&&db.AdCampaignRows.Any(c=>c.Id==x.CampaignId&&c.OwnerTenantId==tenant));
        if(!await query.AnyAsync(ct))return Results.NotFound();
        await query.Where(x=>x.Active).ExecuteUpdateAsync(s=>s.SetProperty(x=>x.Active,false),ct);
        return Results.NoContent();
    }
    private static Task<bool> CampaignAllowed(AdvertisingDbContext db, ClaimsPrincipal user, Guid tenant, Guid campaign, CancellationToken ct) =>
        db.AdCampaignRows.AnyAsync(x => x.Id == campaign && (x.OwnerTenantId == tenant || (user.IsInRole("Admin") && x.OwnerTenantId == null)), ct);

    private static async Task<IResult> CreateCreative(Guid tenant, Guid campaign, AdCreative input, AdvertisingDbContext db,
        TenantAccess access, ClaimsPrincipal user, CancellationToken ct)
    {
        if (!await Owner(access, user, tenant, ct) || !await CampaignAllowed(db, user, tenant, campaign, ct)) return Results.NotFound();
        if (string.IsNullOrWhiteSpace(input.Name) || input.Name.Length > 200 || string.IsNullOrWhiteSpace(input.MediaKey) ||
            input.MediaKey.Length > 500 || !input.MediaKey.StartsWith($"tenants/{tenant:D}/", StringComparison.OrdinalIgnoreCase) ||
            input.MediaKey.Contains("..", StringComparison.Ordinal) || input.MediaKey.Contains('\\') ||
            input.MediaKind is not ("Audio" or "Video" or "Image") || input.DurationSeconds is < 1 or > 300) return Results.BadRequest();
        input.Id = Guid.NewGuid(); input.CampaignId = campaign; input.Approved = false; input.Active = true;
        db.AdCreativeRows.Add(input); await db.SaveChangesAsync(ct); return Results.Ok(new { input.Id });
    }

    private static async Task<IResult> CreateTarget(Guid tenant, Guid campaign, AdTarget input, AdvertisingDbContext db,
        TenantAccess access, ClaimsPrincipal user, CancellationToken ct)
    {
        if (!await Owner(access, user, tenant, ct) || !await CampaignAllowed(db, user, tenant, campaign, ct)) return Results.NotFound();
        if (input.CenterId is Guid center && !await CenterAllowed(access, user, tenant, center, ct)) return Results.NotFound();
        if (input.CategoryId is Guid category && !await db.AdCategoryRows.AnyAsync(x => x.Id == category && x.Active, ct)) return Results.NotFound();
        if (!string.Equals(input.Placement, "Any", StringComparison.Ordinal) && !ValidPlacement(input.Placement)) return Results.BadRequest();
        input.Id = Guid.NewGuid(); input.CampaignId = campaign; input.TenantId = tenant;
        db.AdTargetRows.Add(input); await db.SaveChangesAsync(ct); return Results.Ok(new { input.Id });
    }

    private static async Task<IResult> ApproveCampaign(Guid tenant, Guid campaign, AdvertisingDbContext db,
        TenantAccess access, ClaimsPrincipal user, CancellationToken ct)
    {
        if (!await Owner(access, user, tenant, ct) || !await CampaignAllowed(db, user, tenant, campaign, ct)) return Results.NotFound();
        await db.AdCampaignRows.Where(x => x.Id == campaign).ExecuteUpdateAsync(s => s.SetProperty(x => x.Approved, true), ct);
        return Results.NoContent();
    }

    private static async Task<IResult> ApproveCreative(Guid tenant, Guid creative, AdvertisingDbContext db,
        TenantAccess access, ClaimsPrincipal user, CancellationToken ct)
    {
        if (!await Owner(access, user, tenant, ct)) return Results.NotFound();
        var row = await db.AdCreativeRows.SingleOrDefaultAsync(x => x.Id == creative, ct);
        if (row is null || !await CampaignAllowed(db, user, tenant, row.CampaignId, ct)) return Results.NotFound();
        row.Approved = true; await db.SaveChangesAsync(ct); return Results.NoContent();
    }

    private static async Task<IResult> CreateCategory(Guid tenant, AdCategory input, AdvertisingDbContext db,
        TenantAccess access, ClaimsPrincipal user, CancellationToken ct)
    {
        if (!await Owner(access, user, tenant, ct)) return Results.NotFound();
        if (string.IsNullOrWhiteSpace(input.Name) || input.Name.Length > 150) return Results.BadRequest();
        if (input.ParentId is Guid parent && !await db.AdCategoryRows.AnyAsync(x => x.Id == parent && x.Active, ct)) return Results.NotFound();
        input.Id = Guid.NewGuid(); input.Active = true; db.AdCategoryRows.Add(input); await db.SaveChangesAsync(ct);
        return Results.Ok(new { input.Id });
    }

    private static async Task<IResult> MapCategory(Guid tenant, Guid center, ContextCategory input, AdvertisingDbContext db,
        RadioDbContext radio, TenantAccess access, ClaimsPrincipal user, CancellationToken ct)
    {
        if (!await CenterAllowed(access, user, tenant, center, ct) || !await db.AdCategoryRows.AnyAsync(x => x.Id == input.CategoryId && x.Active, ct))
            return Results.NotFound();
        var centers = access.Centers(user, tenant).Where(x => x.PublicId == center);
        if (input.ContentId is Guid content && !await radio.SingleContents.AnyAsync(x => x.PublicId == content &&
            centers.Any(c => c.Id == x.VodCenterId), ct) && !await radio.SeriesContents.AnyAsync(x => x.PublicId == content &&
            centers.Any(c => c.Id == x.VodCenterId), ct)) return Results.NotFound();
        input.Id = Guid.NewGuid(); input.TenantId = tenant; input.CenterId = center;
        db.ContextCategoryRows.Add(input); await db.SaveChangesAsync(ct); return Results.Ok(new { input.Id });
    }

    private static async Task<IResult> BreakPlan(Guid tenant, Guid center, Guid contentId, AdvertisingDbContext db,
        RadioDbContext radio, TenantAccess access, ClaimsPrincipal user, HttpContext http, CancellationToken ct)
    {
        var centers = access.Centers(user, tenant).Where(x => x.PublicId == center);
        if (!await centers.AnyAsync(ct)) return Results.NotFound();
        var library = http.RequestServices.GetService<LibraryDbContext>();
        if (library is null) return Results.StatusCode(503);
        var now = DateTimeOffset.UtcNow;
        var item = await library.Contents.AsNoTracking().Where(x => x.TenantId == tenant && x.Id == contentId &&
            x.Status == "Published" && library.Publications.Any(p => p.TenantId == tenant && p.CenterId == center &&
                p.ContentId == x.Id && p.Enabled && p.StartUtc <= now && (p.EndUtc == null || p.EndUtc > now)))
            .Select(x => new { x.DurationMilliseconds }).SingleOrDefaultAsync(ct);
        if (item?.DurationMilliseconds is not (> 0 and <= 86400000)) return Results.NotFound();
        if (!await PlaybackAccess.IsPublishedAsync(library,tenant,center,contentId,now,ct) ||
            !await library.Rights.AnyAsync(r => r.TenantId==tenant && r.ContentId==contentId && r.AllowAdvertising,ct))
            return Results.Ok(Array.Empty<object>());
        var p = await db.AdvertisingPolicyRows.AsNoTracking().SingleOrDefaultAsync(x => x.TenantId == tenant && x.CenterId == center, ct);
        if (p is null || !p.Enabled || string.Equals(p.Mode, "AdFree", StringComparison.Ordinal)) return Results.Ok(Array.Empty<object>());
        var result = new List<object>();
        var seconds = (int)Math.Ceiling(item.DurationMilliseconds.Value / 1000d);
        if (p.PreRoll) result.Add(new { positionSeconds = 0, placement = "Pre", breakKey = "pre" });
        if (p.MidRollSeconds > 0 && seconds >= p.MinContentSeconds)
            for (var i = p.MidRollSeconds; i < seconds && result.Count < 1000; i += p.MidRollSeconds)
                result.Add(new { positionSeconds = i, placement = "Mid", breakKey = $"mid-{i}" });
        if (p.PostRoll) result.Add(new { positionSeconds = seconds, placement = "Post", breakKey = "post" });
        return Results.Ok(result);
    }

    private static async Task<IResult> CreateContract(Guid tenant, AdContract input, AdvertisingDbContext db,
        TenantAccess access, ClaimsPrincipal user, CancellationToken ct)
    {
        if (!await Owner(access, user, tenant, ct) || !await CampaignAllowed(db, user, tenant, input.CampaignId, ct))
            return Results.NotFound();
        if (input.EndUtc <= input.StartUtc || input.PlatformRevenuePercent is < 0 or > 100 || input.ContractValue < 0 ||
            input.Currency is null || input.Currency.Length != 3) return Results.BadRequest();
        if (!await db.AdCampaignRows.AnyAsync(x => x.Id == input.CampaignId && x.AdvertiserId == input.AdvertiserId, ct))
            return Results.NotFound();
        input.Id = Guid.NewGuid(); input.TenantId = tenant; input.Status = "Draft";
        db.AdContractRows.Add(input); await db.SaveChangesAsync(ct); return Results.Ok(new { input.Id });
    }

    private static async Task<IResult> CreateProductionOrder(Guid tenant, AdProductionOrder input, AdvertisingDbContext db,
        TenantAccess access, ClaimsPrincipal user, CancellationToken ct)
    {
        if (!await Owner(access, user, tenant, ct)) return Results.NotFound();
        if (string.IsNullOrWhiteSpace(input.Brief) || input.Brief.Length > 4000) return Results.BadRequest();
        if (!await db.AdvertiserRows.AnyAsync(x => x.Id == input.AdvertiserId &&
            (x.OwnerTenantId == tenant || (user.IsInRole("Admin") && x.OwnerTenantId == null)), ct)) return Results.NotFound();
        input.Id = Guid.NewGuid(); input.TenantId = tenant; input.CreatedUtc = DateTimeOffset.UtcNow; input.Status = "Requested";
        db.AdProductionOrderRows.Add(input); await db.SaveChangesAsync(ct); return Results.Ok(new { input.Id });
    }

    private static async Task<IResult> Statistics(Guid tenant, Guid campaign, AdvertisingDbContext db, TenantAccess access,
        ClaimsPrincipal user, CancellationToken ct, DateTimeOffset? from = null, DateTimeOffset? to = null)
    {
        if (!await Owner(access, user, tenant, ct) || !await CampaignAllowed(db, user, tenant, campaign, ct))
            return Results.NotFound();
        var end = to ?? DateTimeOffset.UtcNow;
        var start = from ?? end.AddDays(-30);
        if (end <= start || end - start > TimeSpan.FromDays(366)) return Results.BadRequest();
        var deliveries = db.AdDeliveryRows.Where(x => x.TenantId == tenant && x.CampaignId == campaign &&
            x.CreatedUtc >= start && x.CreatedUtc < end);
        var events = await db.AdPlaybackEventRows.Where(x => deliveries.Any(d => d.Id == x.DeliveryId))
            .GroupBy(x => x.EventType).Select(g => new { type = g.Key, count = g.LongCount() }).ToListAsync(ct);
        return Results.Ok(new { issued = await deliveries.LongCountAsync(ct), events, billable = false });
    }

    private static async Task<IResult> CreateExclusivity(Guid tenant, AdExclusivity input, AdvertisingDbContext db,
        TenantAccess access, ClaimsPrincipal user, CancellationToken ct)
    {
        if (!await Owner(access, user, tenant, ct)) return Results.NotFound();
        if (input.EndUtc <= input.StartUtc || (!string.Equals(input.Placement, "Any", StringComparison.Ordinal) && !ValidPlacement(input.Placement))) return Results.BadRequest();
        if (input.CenterId is Guid center && !await CenterAllowed(access, user, tenant, center, ct)) return Results.NotFound();
        if (input.CategoryId is Guid category && !await db.AdCategoryRows.AnyAsync(x => x.Id == category && x.Active, ct)) return Results.NotFound();
        if (!await db.AdvertiserRows.AnyAsync(x => x.Id == input.AdvertiserId && x.Active &&
            (x.OwnerTenantId == null || x.OwnerTenantId == tenant), ct)) return Results.NotFound();
        await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, ct);
        if (await db.AdExclusivityRows.AnyAsync(x => x.TenantId == tenant && x.StartUtc < input.EndUtc && x.EndUtc > input.StartUtc &&
            (x.CenterId == null || input.CenterId == null || x.CenterId == input.CenterId) &&
            (x.CategoryId == null || input.CategoryId == null || x.CategoryId == input.CategoryId) &&
            (x.Placement == "Any" || input.Placement == "Any" || x.Placement == input.Placement) &&
            x.AdvertiserId != input.AdvertiserId, ct)) return Results.Conflict("Overlapping exclusive contract.");
        input.Id = Guid.NewGuid(); input.TenantId = tenant; db.AdExclusivityRows.Add(input);
        await db.SaveChangesAsync(ct); await tx.CommitAsync(ct); return Results.Ok(new { input.Id });
    }
}
