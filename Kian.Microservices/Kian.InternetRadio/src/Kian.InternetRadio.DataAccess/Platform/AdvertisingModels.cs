namespace Kian.InternetRadio.DataAccess.Platform;

public sealed class AdvertisingPolicy
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TenantId { get; set; }
    public Guid CenterId { get; set; }
    public string Mode { get; set; } = string.Empty;
    public int PlatformShare { get; set; }
    public bool PreRoll { get; set; }
    public int MidRollSeconds { get; set; }
    public bool PostRoll { get; set; }
    public int MinContentSeconds { get; set; }
    public int MaxAdsPerBreak { get; set; }
    public int MaxAdSeconds { get; set; }
    public int FrequencyCap { get; set; }
    public bool Enabled { get; set; }
}

public sealed class Advertiser
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid? OwnerTenantId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Industry { get; set; } = string.Empty;
    public bool Active { get; set; }
}

public sealed class AdCategory
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid? ParentId { get; set; }
    public string Name { get; set; } = string.Empty;
    public bool Active { get; set; }
}

public sealed class AdCampaign
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid? OwnerTenantId { get; set; }
    public Guid AdvertiserId { get; set; }
    public string Name { get; set; } = string.Empty;
    public DateTimeOffset StartUtc { get; set; }
    public DateTimeOffset EndUtc { get; set; }
    public int Priority { get; set; }
    public int Weight { get; set; }
    public bool Approved { get; set; }
    public bool Active { get; set; }
    public long? MaxImpressions { get; set; }
    public decimal? Budget { get; set; }
    public string Currency { get; set; } = string.Empty;
    public string PricingModel { get; set; } = string.Empty;
    public decimal UnitPrice { get; set; }
}

public sealed class AdCreative
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CampaignId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string MediaKey { get; set; } = string.Empty;
    public string MediaKind { get; set; } = string.Empty;
    public int DurationSeconds { get; set; }
    public bool Approved { get; set; }
    public bool Active { get; set; }
}

public sealed class AdTarget
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CampaignId { get; set; }
    public Guid TenantId { get; set; }
    public Guid? CenterId { get; set; }
    public Guid? CategoryId { get; set; }
    public string Placement { get; set; } = string.Empty;
    public bool Excluded { get; set; }
}

public sealed class ContextCategory
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TenantId { get; set; }
    public Guid CenterId { get; set; }
    public Guid? ContentId { get; set; }
    public Guid CategoryId { get; set; }
}

public sealed class AdExclusivity
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TenantId { get; set; }
    public Guid? CenterId { get; set; }
    public Guid? CategoryId { get; set; }
    public string Placement { get; set; } = string.Empty;
    public Guid AdvertiserId { get; set; }
    public DateTimeOffset StartUtc { get; set; }
    public DateTimeOffset EndUtc { get; set; }
}

public sealed class AdContract
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TenantId { get; set; }
    public Guid AdvertiserId { get; set; }
    public Guid CampaignId { get; set; }
    public DateTimeOffset StartUtc { get; set; }
    public DateTimeOffset EndUtc { get; set; }
    public decimal PlatformRevenuePercent { get; set; }
    public decimal ContractValue { get; set; }
    public string Currency { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
}

public sealed class AdDelivery
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TenantId { get; set; }
    public Guid CenterId { get; set; }
    public Guid CampaignId { get; set; }
    public Guid CreativeId { get; set; }
    public long UserId { get; set; }
    public Guid SessionId { get; set; }
    public string BreakKey { get; set; } = string.Empty;
    public string Placement { get; set; } = string.Empty;
    public DateTimeOffset CreatedUtc { get; set; }
    public DateTimeOffset ExpiresUtc { get; set; }
}

public sealed class AdPlaybackEvent
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid DeliveryId { get; set; }
    public string EventType { get; set; } = string.Empty;
    public DateTimeOffset CreatedUtc { get; set; }
    public int PositionSeconds { get; set; }
}

public sealed class AdProductionOrder
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TenantId { get; set; }
    public Guid AdvertiserId { get; set; }
    public string Brief { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
    public DateTimeOffset CreatedUtc { get; set; }
}
