#nullable enable
using System.Security.Claims;
using Kian.InternetRadio.Api.Tenancy;
using Kian.InternetRadio.Api.Platform.Infrastructure;
using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Api.Platform;

internal static class OnDemandAdDelivery
{
    internal static void Map(RouteGroupBuilder group)
    {
        var g=group.MapGroup("/sessions/{session:guid}/deliveries/{delivery:guid}");
        g.MapGet("/media",Media);
        g.MapPost("/events",Event);
    }

    private sealed record Authorized(AdDelivery Delivery,AdCreative Creative,Guid Owner,Guid Asset,DateTimeOffset Deadline);
    internal static Guid? ParseAsset(string key,Guid tenant)
    {
        var prefix=$"tenants/{tenant:D}/assets/";
        const string suffix="/original";
        if(string.IsNullOrEmpty(key) || key.Length!=prefix.Length+36+suffix.Length || !key.StartsWith(prefix,StringComparison.Ordinal) || !key.EndsWith(suffix,StringComparison.Ordinal))return null;
        var id=key[prefix.Length..^suffix.Length];
        return Guid.TryParseExact(id,"D",out var asset) && asset!=Guid.Empty && string.Equals(key, $"{prefix}{asset:D}{suffix}", StringComparison.Ordinal)?asset:null;
    }

    private static async Task<Authorized?> Authorize(Guid tenant,Guid session,Guid delivery,LibraryDbContext db,
        AdvertisingDbContext ads,TenantAccess access,ClaimsPrincipal user,HttpContext http,CancellationToken ct)
    {
        var now=DateTimeOffset.UtcNow;var actor=AudienceEntitlement.Actor(user);
        if(actor<=0)return null;
        var parent=await db.PlaybackSessions.AsNoTracking().SingleOrDefaultAsync(x=>x.TenantId==tenant && x.Id==session && x.UserId==actor && x.EndedUtc==null && x.ExpiresUtc>now && x.DrmPackageId==null && x.LearningCourseId==null && x.RegionalCountry==null,ct);
        if(parent is null || !await access.Centers(user,tenant).AnyAsync(x=>x.PublicId==parent.CenterId,ct))return null;
        var config=http.RequestServices.GetRequiredService<IConfiguration>();
        if(!await PlaybackAccess.HlsAuthorizedAsync(db,parent,http,config,now,ct) || !await PlaybackAdmission.DeliveryAllowedAsync(db,http,config,tenant,now,ct) ||
            !await db.Rights.AnyAsync(x=>x.TenantId==tenant && x.ContentId==parent.ContentId && x.AllowAdvertising && x.ValidFromUtc<=now && (x.ValidUntilUtc==null || x.ValidUntilUtc>now),ct))return null;
        var policy=await ads.AdvertisingPolicyRows.AsNoTracking().SingleOrDefaultAsync(x=>x.TenantId==tenant && x.CenterId==parent.CenterId && x.Enabled,ct);
        if(policy is null || string.Equals(policy.Mode, "AdFree", StringComparison.Ordinal))return null;
        var row=await (from d in ads.AdDeliveryRows.AsNoTracking()
            join c in ads.AdCreativeRows.AsNoTracking() on d.CreativeId equals c.Id
            join p in ads.AdCampaignRows.AsNoTracking() on d.CampaignId equals p.Id
            join a in ads.AdvertiserRows.AsNoTracking() on p.AdvertiserId equals a.Id
            where d.Id==delivery && d.TenantId==tenant && d.CenterId==parent.CenterId && d.SessionId==session &&
                d.UserId==actor && (d.Placement=="Pre" || d.Placement=="Mid" || d.Placement=="Post") && d.ExpiresUtc>now && c.CampaignId==p.Id &&
                c.Active && c.Approved && p.Active && p.Approved && a.Active && a.OwnerTenantId==p.OwnerTenantId &&
                p.StartUtc<=now && p.EndUtc>now && (p.OwnerTenantId==null || p.OwnerTenantId==tenant) &&
                (policy.Mode!="TenantExclusive" || p.OwnerTenantId==tenant) &&
                (policy.Mode!="PlatformExclusive" || p.OwnerTenantId==null) &&
                c.MediaKind==parent.MediaKind && c.DurationSeconds<=policy.MaxAdSeconds
            select new{Delivery=d,Creative=c,Campaign=p}).SingleOrDefaultAsync(ct);
        if(row is null)return null;
        // Only same-tenant assets are exposed by this pilot, including platform campaigns explicitly provisioned for this tenant.
        var asset=ParseAsset(row.Creative.MediaKey,tenant);
        if(asset is null)return null;
        if(!(config.GetSection("OnDemandAdvertising:AllowedAssetIds").Get<Guid[]>()??[]).Contains(asset.Value))return null;
        if(await DrmProtection.IsRequiredAsync(db,tenant,ct) || HlsSessionEncryption.Enabled(config) || await db.PlaybackWatermarkPolicies.AnyAsync(x=>x.TenantId==tenant && x.Enabled,ct))return null;
        var deadline=new[]{parent.ExpiresUtc,row.Delivery.ExpiresUtc,row.Campaign.EndUtc}.Min();
        return new(row.Delivery,row.Creative,tenant,asset.Value,deadline);
    }

    private static async Task<IResult> Media(Guid tenant,Guid session,Guid delivery,LibraryDbContext db,
        TenantAccess access,ClaimsPrincipal user,HttpContext http,IConfiguration config,CancellationToken ct)
    {
        http.Response.Headers.CacheControl="private, no-store";
        if(!config.GetValue<bool>("OnDemandAdvertising:Enabled") || !config.GetValue<bool>("OnDemandAdvertising:MediaEnabled"))return Results.NotFound();
        var ads=http.RequestServices.GetService<AdvertisingDbContext>();
        var assets=http.RequestServices.GetService<MediaAssetDbContext>();
        var library=db;
        var router=http.RequestServices.GetService<MediaStorageRouter>();
        if(ads is null)return Results.StatusCode(503);
        var grant=await Authorize(tenant,session,delivery,db,ads,access,user,http,ct);
        if(grant is null)return Results.NotFound();
        if(assets is null || router is null)return Results.StatusCode(503);
        // Ads must be explicitly provisioned in the operator-managed allowlist, not arbitrary library originals.
        var allowed=config.GetSection("OnDemandAdvertising:AllowedAssetIds").Get<Guid[]>()??[];
        if(!allowed.Contains(grant.Asset))return Results.NotFound();
        var asset=await assets.Assets.AsNoTracking().SingleOrDefaultAsync(x=>x.Id==grant.Asset && x.TenantId==tenant && x.Status=="Ready" && x.StorageKey==grant.Creative.MediaKey,ct);
        if(asset is null || !asset.ContentType.StartsWith(string.Equals(grant.Creative.MediaKind, "Audio", StringComparison.Ordinal)?"audio/":"video/",StringComparison.Ordinal) ||
            asset.DurationMilliseconds is not long duration || duration<=0 || Math.Abs(duration-grant.Creative.DurationSeconds*1000L)>1000)return Results.NotFound();
        if(!await library.Contents.AnyAsync(x=>x.TenantId==tenant && x.Id==asset.ContentId && !x.ClassroomPrivate && !db.RegionalRights.Any(g=>g.TenantId==tenant && g.ContentId==x.Id) && !db.ContentAccessPolicies.Any(p=>p.TenantId==tenant && p.ContentId==x.Id && p.Mode!="Free"),ct))return Results.NotFound();
        if(await DrmProtection.IsRequiredAsync(library,tenant,ct) || HlsSessionEncryption.Enabled(config) ||
            await library.PlaybackWatermarkPolicies.AnyAsync(x=>x.TenantId==tenant && x.Enabled,ct) ||
            await assets.WatermarkPolicies.AnyAsync(x=>x.TenantId==tenant && x.Enabled,ct) ||
            !await StorageRegionPolicy.AllowsAsync(assets,tenant,asset.StorageLocationCode,ct))return Results.NotFound();
        var final=await Authorize(tenant,session,delivery,db,ads,access,user,http,ct);
        if(final is null || final.Asset!=grant.Asset)return Results.NotFound();
        var seconds=Math.Min(15,(int)Math.Floor((final.Deadline-DateTimeOffset.UtcNow).TotalSeconds)-1);
        if(seconds<1)return Results.NotFound();
        var target=router.Resolve(asset.StorageLocationCode);
        return Results.Ok(new{url=new S3MediaStore(target.Client,target.Options).CreateReadUrl(tenant,asset.Id,TimeSpan.FromSeconds(seconds)),expiresInSeconds=seconds,billable=false});
    }

    internal static bool ValidEvent(string type,int position,int duration,double elapsed,bool started,bool terminal)
    {
        if(duration<1 || position<0 || position>duration || position>elapsed+2 || terminal)return false;
        return type switch
        {
            "Start"=>!started && position<=2,
            "Quartile25"=>started && position>=Math.Ceiling(duration*.25),
            "Quartile50"=>started && position>=Math.Ceiling(duration*.5),
            "Quartile75"=>started && position>=Math.Ceiling(duration*.75),
            "Complete"=>started && position==duration && elapsed>=duration-2,
            "Skip" or "Click"=>started,
            _=>false
        };
    }

    private static async Task<IResult> Event(Guid tenant,Guid session,Guid delivery,AdvertisingEndpoints.EventRequest input,
        LibraryDbContext db,TenantAccess access,ClaimsPrincipal user,HttpContext http,IConfiguration config,CancellationToken ct)
    {
        http.Response.Headers.CacheControl="private, no-store";
        if(!config.GetValue<bool>("OnDemandAdvertising:Enabled") || !config.GetValue<bool>("OnDemandAdvertising:MediaEnabled"))return Results.NotFound();
        var ads=http.RequestServices.GetService<AdvertisingDbContext>();
        if(ads is null)return Results.StatusCode(503);
        var grant=await Authorize(tenant,session,delivery,db,ads,access,user,http,ct);
        if(grant is null)return Results.NotFound();
        await using var tx=await ads.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
        var events=await ads.AdPlaybackEventRows.AsNoTracking().Where(x=>x.DeliveryId==delivery).ToListAsync(ct);
        if(events.Any(x=>string.Equals(x.EventType, input.Type, StringComparison.Ordinal)))return Results.NoContent();
        var start=events.SingleOrDefault(x=>string.Equals(x.EventType, "Start", StringComparison.Ordinal));
        var now=DateTimeOffset.UtcNow;
        if(!ValidEvent(input.Type,input.PositionSeconds,grant.Creative.DurationSeconds,(now-(start?.CreatedUtc??grant.Delivery.CreatedUtc)).TotalSeconds,
            start is not null,events.Any(x=>string.Equals(x.EventType, "Complete", StringComparison.Ordinal) || string.Equals(x.EventType, "Skip", StringComparison.Ordinal))))return Results.BadRequest();
        ads.AdPlaybackEventRows.Add(new AdPlaybackEvent{DeliveryId=delivery,EventType=input.Type,PositionSeconds=input.PositionSeconds,CreatedUtc=now});
        await ads.SaveChangesAsync(ct);await tx.CommitAsync(ct);return Results.NoContent();
    }
}
