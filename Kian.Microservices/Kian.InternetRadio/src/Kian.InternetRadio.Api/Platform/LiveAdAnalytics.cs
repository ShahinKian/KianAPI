#nullable enable
using System.Security.Claims;
using Kian.InternetRadio.Api.Tenancy;
using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Api.Platform;

internal static class LiveAdAnalytics
{
    internal static void Map(RouteGroupBuilder group)=>
        group.MapGet("/centers/{center:guid}/advertising/live-report",Report);

    internal static decimal? EstimateCpm(long starts,decimal price,string model)=>
        starts>=0 && price>=0 && string.Equals(model, "CPM", StringComparison.Ordinal)?decimal.Round(starts*price/1000m,4,MidpointRounding.ToEven):null;

    private static async Task<IResult> Report(Guid tenant,Guid center,TenantAccess access,ClaimsPrincipal user,HttpContext http,
        CancellationToken ct,DateTimeOffset? from=null,DateTimeOffset? to=null)
    {
        http.Response.Headers.CacheControl="private, no-store";
        if(!await access.Centers(user,tenant,true).AnyAsync(x=>x.PublicId==center,ct))return Results.NotFound();
        var end=to??DateTimeOffset.UtcNow;var start=from??end.AddDays(-7);
        if(end<=start || end-start>TimeSpan.FromDays(31))return Results.BadRequest();
        var db=http.RequestServices.GetService<AdvertisingDbContext>();
        if(db is null)return Results.StatusCode(503);
        var deliveries=db.AdDeliveryRows.AsNoTracking().Where(x=>x.TenantId==tenant && x.CenterId==center && x.Placement=="Live" && x.CreatedUtc>=start && x.CreatedUtc<end);
        var counts=await deliveries.GroupBy(x=>x.CampaignId).Select(g=>new{CampaignId=g.Key,Issued=g.LongCount()})
            .OrderBy(x=>x.CampaignId).Take(201).ToListAsync(ct);
        var ids=counts.Take(200).Select(x=>x.CampaignId).ToArray();
        var events=await (from e in db.AdPlaybackEventRows.AsNoTracking() join d in deliveries on e.DeliveryId equals d.Id
            where ids.Contains(d.CampaignId) group e by new{d.CampaignId,e.EventType} into g
            select new{g.Key.CampaignId,g.Key.EventType,Count=g.LongCount()}).ToListAsync(ct);
        var pricing=await db.AdCampaignRows.AsNoTracking().Where(x=>ids.Contains(x.Id) && (x.OwnerTenantId==null || x.OwnerTenantId==tenant))
            .Select(x=>new{x.Id,x.Currency,x.PricingModel,x.UnitPrice}).ToListAsync(ct);
        var contracts=await db.AdContractRows.AsNoTracking().Where(x=>x.TenantId==tenant && ids.Contains(x.CampaignId) &&
            x.StartUtc<=start && x.EndUtc>=end && x.Status=="Active").Take(401).ToListAsync(ct);
        var rows=counts.Take(200).Select(x=>{
            long Count(string type)=>events.Where(e=>e.CampaignId==x.CampaignId && string.Equals(e.EventType, type, StringComparison.Ordinal)).Sum(e=>e.Count);
            var starts=Count("Start");var completed=Count("Complete");var p=pricing.SingleOrDefault(p=>p.Id==x.CampaignId);
            var estimate=p is null?null:EstimateCpm(starts,p.UnitPrice,p.PricingModel);
            var matching=contracts.Where(k=>k.CampaignId==x.CampaignId && string.Equals(k.Currency, p?.Currency, StringComparison.Ordinal) && k.PlatformRevenuePercent>=0 && k.PlatformRevenuePercent<=100).ToArray();
            decimal? platform=estimate.HasValue && contracts.Count<=400 && matching.Length==1?
                decimal.Round(estimate.Value*matching[0].PlatformRevenuePercent/100m,4):null;
            return new{x.CampaignId,x.Issued,starts,completed,skips=Count("Skip"),clicks=Count("Click"),
                completionRate=starts==0?0:Math.Round(completed*100m/starts,2),
                currency=p?.Currency,estimatedGross=estimate,estimatedPlatform=platform,
                estimatedTenant=platform.HasValue?estimate-platform:null,billable=false};
        }).ToArray();
        return Results.Ok(new{from=start,to=end,items=rows,truncated=counts.Count>200,pricingBasis="CurrentCampaignPrice",verified=false,billable=false});
    }
}
