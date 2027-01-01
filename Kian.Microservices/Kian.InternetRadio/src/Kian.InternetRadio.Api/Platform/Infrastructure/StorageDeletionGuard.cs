using Amazon.S3.Model;

namespace Kian.InternetRadio.Api.Platform.Infrastructure;

public static class StorageDeletionGuard
{
    // Reject versioned or suspended buckets, or unsupported/failed probes.
    public static async Task<bool> IsSafeAsync(MediaStorageTarget target,string prefix,CancellationToken ct)
    {
        var versioning=await target.Client.GetBucketVersioningAsync(new GetBucketVersioningRequest
            { BucketName=target.Options.Bucket },ct);
        var status=versioning.VersioningConfig?.Status?.Value;
        if(!string.IsNullOrEmpty(status) && !string.Equals(status, "Off", StringComparison.Ordinal)) return false;
        var uploads=await target.Client.ListMultipartUploadsAsync(new ListMultipartUploadsRequest
            { BucketName=target.Options.Bucket,Prefix=prefix,MaxUploads=1 },ct);
        return uploads.IsTruncated!=true && (uploads.MultipartUploads?.Count??0)==0;
    }
}
