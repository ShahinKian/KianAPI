using Amazon.S3;
using Amazon.S3.Model;
using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Api.Platform.Infrastructure;

public sealed record InventoryObject(string Key,long SizeBytes,string Classification);
public sealed record InventoryPage(IReadOnlyList<InventoryObject> Objects,string? ContinuationToken,long PageBytes);

public sealed class MediaInventoryService(MediaStorageRouter router)
{
    public async Task<InventoryPage> ScanAsync(MediaAssetDbContext db,Guid tenant,string? continuation,CancellationToken ct,string location="primary")
    {
        var (storage,options)=router.Resolve(location);
        var prefix=$"tenants/{tenant:D}/assets/";
        var page=await storage.ListObjectsV2Async(new ListObjectsV2Request
        {
            BucketName=options.Bucket,Prefix=prefix,MaxKeys=500,ContinuationToken=continuation
        },ct);
        var objects=page.S3Objects ?? [];
        var ids=objects.Select(x=>ParseAssetId(x.Key,prefix)).Where(x=>x.HasValue)
            .Select(x=>x!.Value).Distinct().ToArray();
        var assets=await db.Assets.AsNoTracking().Where(x=>x.TenantId==tenant && ids.Contains(x.Id))
            .ToDictionaryAsync(x=>x.Id,ct);
        var variants=await db.Variants.AsNoTracking().Where(x=>x.TenantId==tenant && ids.Contains(x.AssetId)).ToListAsync(ct);
        var result=new List<InventoryObject>(objects.Count);
        foreach (var item in objects)
        {
            var id=ParseAssetId(item.Key,prefix);
            var classification="UnknownKey";
            if (id.HasValue)
            {
                if (!assets.TryGetValue(id.Value,out var asset)) classification="UnreferencedAsset";
                else if (string.Equals(asset.StorageLocationCode, location, StringComparison.Ordinal) && string.Equals(item.Key, MultipartMediaStore.Key(tenant,asset.Id), StringComparison.Ordinal))
                    classification=asset.SizeBytes==item.Size.GetValueOrDefault()?"Original":"SizeMismatch";
                else if (variants.Any(v=>v.AssetId==asset.Id && string.Equals(v.StorageLocationCode, location, StringComparison.Ordinal) && item.Key.StartsWith(v.ObjectPrefix,StringComparison.Ordinal)))
                    classification="RegisteredVariant";
                else if (asset.Status is "Pending" or "Uploaded" || asset.ProcessingLeaseId!=null)
                    classification="InFlight";
                else classification="UnregisteredDerivative";
            }
            result.Add(new InventoryObject(item.Key,item.Size.GetValueOrDefault(),classification));
        }
        return new InventoryPage(result,page.IsTruncated==true?page.NextContinuationToken:null,result.Sum(x=>x.SizeBytes));
    }

    private static Guid? ParseAssetId(string key,string prefix)
    {
        if (!key.StartsWith(prefix,StringComparison.Ordinal)) return null;
        var suffix=key.AsSpan(prefix.Length);
        var slash=suffix.IndexOf('/');
        return slash>0 && Guid.TryParseExact(suffix[..slash],"D",out var id)?id:null;
    }
}
