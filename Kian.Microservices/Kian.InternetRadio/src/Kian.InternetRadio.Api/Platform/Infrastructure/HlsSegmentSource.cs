using Amazon.S3;
using Amazon.S3.Model;
using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Api.Platform.Infrastructure;

public static class HlsSegmentSource
{
    // Buffer a bounded complete segment before responding so failures during
    // storage reads can still be retried on an alternate verified copy.
    public const int MaxSegmentBytes=32*1024*1024;
    public static async Task<byte[]?> ReadAsync(MediaAssetDbContext db,MediaStorageRouter router,MediaVariant variant,
        string relative,IConfiguration configuration,StorageHealthRegistry health,CancellationToken ct)
    {
        var candidates=new List<(string Code,string Prefix)> { (variant.StorageLocationCode,variant.ObjectPrefix) };
        if(configuration.GetValue<bool>("Storage:HlsFailoverEnabled"))
        {
            var replicas=await db.VariantReplicas.AsNoTracking().Where(x=>x.TenantId==variant.TenantId &&
                x.AssetId==variant.AssetId && x.VariantId==variant.Id && x.Status=="Verified" &&
                x.Purpose!="Archive" && (x.SourceCode==variant.StorageLocationCode || x.Purpose=="Restore") && x.SizeBytes==variant.SizeBytes && x.ObjectCount>0 &&
                !db.ReplicaDisposals.Any(d=>d.TenantId==x.TenantId && d.Kind=="HLS" && d.ReplicaId==x.Id && d.Status=="Held"))
                .OrderByDescending(x=>x.VerifiedUtc).ThenBy(x=>x.Id).Take(3).ToListAsync(ct);
            candidates.AddRange(replicas.Select(x=>(x.DestinationCode,HlsReplicaWorker.Prefix(x))));
        }
        foreach(var candidate in candidates)
        {
            if(!router.Contains(candidate.Code) || (configuration.GetValue<bool>("Storage:CircuitBreakerEnabled") &&
                !health.CanAttempt(candidate.Code))) continue;
            if(!await StorageRegionPolicy.AllowsAsync(db,variant.TenantId,candidate.Code,ct))continue;
            var target=router.Resolve(candidate.Code);
            using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(10));
            try
            {
                using var response=await target.Client.GetObjectAsync(new GetObjectRequest
                    { BucketName=target.Options.Bucket,Key=candidate.Prefix+relative },timeout.Token);
                if(response.ContentLength is <=0 or >MaxSegmentBytes) continue;
                var bytes=new byte[checked((int)response.ContentLength)];
                await response.ResponseStream.ReadExactlyAsync(bytes,timeout.Token);
                if(await response.ResponseStream.ReadAsync(new byte[1].AsMemory(),timeout.Token)!=0) continue;
                health.Success(candidate.Code);
                return bytes;
            }
            catch(OperationCanceledException) when(!ct.IsCancellationRequested) { health.Failure(candidate.Code); }
            catch(AmazonS3Exception ex) when(ex.StatusCode==System.Net.HttpStatusCode.NotFound ||
                ex.StatusCode==System.Net.HttpStatusCode.RequestTimeout || (int)ex.StatusCode==429 ||
                (int)ex.StatusCode>=500) { if(ex.StatusCode!=System.Net.HttpStatusCode.NotFound) health.Failure(candidate.Code); }
            catch(HttpRequestException) when(!ct.IsCancellationRequested) { health.Failure(candidate.Code); }
            catch(IOException) when(!ct.IsCancellationRequested) { health.Failure(candidate.Code); }
        }
        return null;
    }
}
