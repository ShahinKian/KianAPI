using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Api.Platform.Infrastructure;

public sealed record StorageUsage(long OriginalBytes,long VariantBytes,long? LimitBytes,bool EnforcementEnabled,long ReservedDerivativeBytes);

public sealed class MediaStorageQuota(IServiceProvider services,IConfiguration configuration)
{
    public bool Enabled => configuration.GetValue<bool>("MediaQuota:Enforce");

    public async Task<long?> LimitAsync(Guid tenant,CancellationToken ct)
    {
        var commercial=services.GetService<CommercialDbContext>();
        if (commercial is null) return null;
        var now=DateTimeOffset.UtcNow;
        return await (from subscription in commercial.Subscriptions.AsNoTracking()
            join plan in commercial.Plans.AsNoTracking() on subscription.PlanId equals plan.Id
            where subscription.TenantId==tenant && subscription.Status=="Active" &&
                subscription.StartsUtc<=now && subscription.EndsUtc>now &&
                commercial.Invoices.Any(i=>i.TenantId==tenant && i.SubscriptionId==subscription.Id && i.Status=="Paid")
            select (long?)plan.StorageLimitBytes).SingleOrDefaultAsync(ct);
    }

    // Includes pending, rejected and failed originals until physical deletion is reconciled.
    // Conservative accounting avoids crediting storage that may still exist.
    public async Task<StorageUsage> UsageAsync(MediaAssetDbContext db,Guid tenant,long? limit,CancellationToken ct)
    {
        var originals=await db.Assets.Where(x=>x.TenantId==tenant && x.Status!="Deleted").SumAsync(x=>(long?)x.SizeBytes,ct) ?? 0;
        var variants=await db.Variants.Where(x=>x.TenantId==tenant).SumAsync(x=>(long?)x.SizeBytes,ct) ?? 0;
        variants+=await db.Captions.Where(x=>x.TenantId==tenant).SumAsync(x=>(long?)x.SizeBytes,ct) ?? 0;
        variants+=await db.Replicas.Where(x=>x.TenantId==tenant).SumAsync(x=>(long?)x.SizeBytes,ct)??0;
        variants+=await db.VariantReplicas.Where(x=>x.TenantId==tenant).SumAsync(x=>(long?)x.SizeBytes,ct)??0;
        variants+=await db.Relocations.Where(x=>x.TenantId==tenant && x.Status!="Released").SumAsync(x=>(long?)x.SizeBytes,ct)??0;
        variants+=await db.VariantRelocations.Where(x=>x.TenantId==tenant && x.Status!="Released").SumAsync(x=>(long?)x.SizeBytes,ct)??0;
        var reserved=await db.Assets.Where(x=>x.TenantId==tenant).SumAsync(x=>(long?)x.ReservedDerivativeBytes,ct) ?? 0;
        return new StorageUsage(originals,variants,limit,Enabled,reserved);
    }

    // Caller must hold a serializable transaction covering this check and the inserted reservation.
    public async Task<bool> CanReserveAsync(MediaAssetDbContext db,Guid tenant,long bytes,long? limit,CancellationToken ct)
    {
        if (!Enabled) return true;
        if (limit is not long cap || cap<=0 || bytes<=0 || bytes>cap) return false;
        var usage=await UsageAsync(db,tenant,limit,ct);
        return usage.OriginalBytes<=cap-bytes && usage.VariantBytes<=cap-bytes-usage.OriginalBytes &&
            usage.ReservedDerivativeBytes<=cap-bytes-usage.OriginalBytes-usage.VariantBytes;
    }
}
