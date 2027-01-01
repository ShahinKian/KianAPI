using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Api.Platform;


public sealed class AdDecisionService(AdvertisingDbContext db)
{
    public async Task<AdChoice?> SelectAsync(Guid tenant, Guid center, long userId, AdRequest request, CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, ct);
        var policy = await db.AdvertisingPolicyRows.AsNoTracking().SingleOrDefaultAsync(x => x.TenantId == tenant && x.CenterId == center, ct);
        if (policy is null || !policy.Enabled || string.Equals(policy.Mode, "AdFree", StringComparison.Ordinal) || request.MaximumAdSeconds is <1 or >600) return null;
        var existing = await db.AdDeliveryRows.AsNoTracking().SingleOrDefaultAsync(x =>
            x.TenantId == tenant && x.UserId == userId && x.SessionId == request.SessionId && x.BreakKey == request.BreakKey, ct);
        if (existing is not null)
        {
            return await ExistingChoiceAsync(existing,tenant,center,policy,request,now,ct);
        }
        if(!await PlacementAllowedAsync(tenant,center,userId,request,policy,now,ct))return null;
        var categories=await CategoriesAsync(tenant,center,request,ct);
        var exclusive = await db.AdExclusivityRows.AsNoTracking().Where(x => x.TenantId == tenant &&
            (x.CenterId == null || x.CenterId == center) && (x.CategoryId == null || categories.Contains(x.CategoryId.Value)) &&
            (x.Placement == "Any" || x.Placement == request.Placement) && x.StartUtc <= now && x.EndUtc > now)
            .Select(x => x.AdvertiserId).Distinct().ToListAsync(ct);
        if (exclusive.Count > 1) return null;
        var candidates = await (from campaign in db.AdCampaignRows.AsNoTracking()
            join advertiser in db.AdvertiserRows on campaign.AdvertiserId equals advertiser.Id
            join creative in db.AdCreativeRows on campaign.Id equals creative.CampaignId
            where campaign.Active && campaign.Approved && advertiser.Active && creative.Active && creative.Approved
                && advertiser.OwnerTenantId == campaign.OwnerTenantId
                && (campaign.OwnerTenantId == null || campaign.OwnerTenantId == tenant)
                && campaign.StartUtc <= now && campaign.EndUtc > now
                && (exclusive.Count == 0 || exclusive.Contains(campaign.AdvertiserId))
                && creative.MediaKind == request.MediaKind && creative.DurationSeconds <= policy.MaxAdSeconds && creative.DurationSeconds <= request.MaximumAdSeconds
                && db.AdTargetRows.Any(t => t.CampaignId == campaign.Id && t.TenantId == tenant && !t.Excluded
                    && (t.CenterId == null || t.CenterId == center) && (t.CategoryId == null || categories.Contains(t.CategoryId.Value))
                    && (t.Placement == "Any" || t.Placement == request.Placement))
                && !db.AdTargetRows.Any(t => t.CampaignId == campaign.Id && t.TenantId == tenant && t.Excluded
                    && (t.CenterId == null || t.CenterId == center) && (t.CategoryId == null || categories.Contains(t.CategoryId.Value))
                    && (t.Placement == "Any" || t.Placement == request.Placement))
            orderby campaign.Priority descending, campaign.Id, creative.Id
            select new { Campaign = campaign, Creative = creative }).Take(200).ToListAsync(ct);
        // Shared allocation is probabilistic, not a contractual guarantee of delivered inventory.
        var platformFirst = string.Equals(policy.Mode, "PlatformPriority", StringComparison.Ordinal) ||
            (string.Equals(policy.Mode, "Shared", StringComparison.Ordinal) && System.Security.Cryptography.RandomNumberGenerator.GetInt32(100) < policy.PlatformShare);
        var eligible = candidates.Where(x => !string.Equals(policy.Mode, "PlatformExclusive", StringComparison.Ordinal) || x.Campaign.OwnerTenantId == null)
            .Where(x => !string.Equals(policy.Mode, "TenantExclusive", StringComparison.Ordinal) || x.Campaign.OwnerTenantId == tenant)
            .OrderByDescending(x => (x.Campaign.OwnerTenantId == null) == platformFirst)
            .ThenByDescending(x => x.Campaign.Priority)
            .ThenBy(x => -Math.Log((System.Security.Cryptography.RandomNumberGenerator.GetInt32(1, int.MaxValue) / (double)int.MaxValue)) / x.Campaign.Weight);
        foreach (var item in eligible)
        {
            var campaign = item.Campaign;
            if(!await CanReserveAsync(campaign,policy,tenant,userId,now,ct))continue;
            var delivery = new AdDelivery { TenantId = tenant, CenterId = center, CampaignId = campaign.Id,
                CreativeId = item.Creative.Id, UserId = userId, SessionId = request.SessionId, BreakKey = request.BreakKey,
                Placement = request.Placement, CreatedUtc = now, ExpiresUtc = now.AddMinutes(5) };
            db.AdDeliveryRows.Add(delivery);
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return new(delivery.Id, item.Creative.Id, item.Creative.DurationSeconds, delivery.ExpiresUtc);
        }
        return null;
    }

    private async Task<AdChoice?> ExistingChoiceAsync(AdDelivery existing,Guid tenant,Guid center,AdvertisingPolicy policy,AdRequest request,DateTimeOffset now,CancellationToken ct)
    {
        if (existing.CenterId != center || !string.Equals(existing.Placement, request.Placement, StringComparison.Ordinal) || existing.ExpiresUtc <= now) return null;
        var old = await db.AdCreativeRows.AsNoTracking().SingleOrDefaultAsync(x => x.Id == existing.CreativeId, ct);
        var current=await db.AdCampaignRows.AsNoTracking().AnyAsync(x=>x.Id==existing.CampaignId && x.Active && x.Approved && x.StartUtc<=now && x.EndUtc>now &&
            (x.OwnerTenantId==null || x.OwnerTenantId==tenant) && (policy.Mode!="TenantExclusive" || x.OwnerTenantId==tenant) &&
            (policy.Mode!="PlatformExclusive" || x.OwnerTenantId==null) && db.AdvertiserRows.Any(a=>a.Id==x.AdvertiserId && a.Active && a.OwnerTenantId==x.OwnerTenantId),ct);
        return !current || old is null || old.CampaignId!=existing.CampaignId || !old.Active || !old.Approved || old.DurationSeconds>Math.Min(policy.MaxAdSeconds,request.MaximumAdSeconds) ? null : new(existing.Id, old.Id, old.DurationSeconds, existing.ExpiresUtc);
    }

    private async Task<bool> PlacementAllowedAsync(Guid tenant,Guid center,long userId,AdRequest request,AdvertisingPolicy policy,DateTimeOffset now,CancellationToken ct)
    {
        if(string.Equals(request.Placement, "Live", StringComparison.Ordinal) && await db.AdDeliveryRows.AnyAsync(x=>x.TenantId==tenant && x.CenterId==center && x.UserId==userId && x.Placement=="Live" && x.CreatedUtc>now.AddSeconds(-Math.Max(60,policy.MidRollSeconds)),ct))return false;
        if (string.Equals(request.Placement, "Mid", StringComparison.Ordinal) && (request.ContentDurationSeconds < policy.MinContentSeconds ||
            !request.BreakKey.StartsWith("mid-", StringComparison.Ordinal) ||
            !int.TryParse(request.BreakKey.AsSpan(4), System.Globalization.CultureInfo.InvariantCulture, out var offset) || offset <= 0 ||
            offset >= request.ContentDurationSeconds || policy.MidRollSeconds <= 0 || offset % policy.MidRollSeconds != 0)) return false;
        if (string.Equals(request.Placement, "Pre", StringComparison.Ordinal) && !policy.PreRoll || string.Equals(request.Placement, "Mid", StringComparison.Ordinal) && policy.MidRollSeconds <= 0 ||
            string.Equals(request.Placement, "Post", StringComparison.Ordinal) && !policy.PostRoll) return false;
        return true;
    }

    private async Task<List<Guid>> CategoriesAsync(Guid tenant,Guid center,AdRequest request,CancellationToken ct)
    {
        var categories = await db.ContextCategoryRows.Where(x => x.TenantId == tenant && x.CenterId == center &&
            (x.ContentId == null || x.ContentId == request.ContentId) && db.AdCategoryRows.Any(c=>c.Id==x.CategoryId && c.Active)).Select(x => x.CategoryId).Distinct().ToListAsync(ct);
        // Expand mapped child categories to their active ancestors.
        var seen = categories.ToHashSet();
        for (var depth = 0; depth < 32; depth++)
        {
            var parents = await db.AdCategoryRows.Where(x => x.Active && categories.Contains(x.Id) && x.ParentId != null)
                .Where(x=>db.AdCategoryRows.Any(p=>p.Id==x.ParentId && p.Active))
                .Select(x => x.ParentId!.Value).Distinct().ToListAsync(ct);
            var added = parents.Where(seen.Add).ToList();
            if (added.Count == 0) break;
            categories.AddRange(added);
        }
        return categories;
    }

    private async Task<bool> CanReserveAsync(AdCampaign campaign,AdvertisingPolicy policy,Guid tenant,long userId,DateTimeOffset now,CancellationToken ct)
    {
        var issued = await db.AdDeliveryRows.LongCountAsync(x => x.CampaignId == campaign.Id, ct);
        if (campaign.MaxImpressions is long maximum && issued >= maximum) return false;
        // Conservative reservation: issued decisions count against the cap, not billable impressions.
        if (campaign.Budget is decimal budget && string.Equals(campaign.PricingModel, "CPM", StringComparison.Ordinal) &&
            (issued + 1) * campaign.UnitPrice / 1000m > budget) return false;
        if (campaign.Budget != null && campaign.PricingModel is not ("CPM" or "Fixed")) return false;
        if (policy.FrequencyCap > 0 && await db.AdDeliveryRows.CountAsync(x => x.CampaignId == campaign.Id &&
            x.TenantId == tenant && x.UserId == userId && x.CreatedUtc >= now.AddDays(-1), ct) >= policy.FrequencyCap) return false;
        return true;
    }
}
