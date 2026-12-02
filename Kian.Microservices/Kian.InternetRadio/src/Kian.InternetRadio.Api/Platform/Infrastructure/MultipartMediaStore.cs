using Amazon.S3;
using Amazon.S3.Model;

namespace Kian.InternetRadio.Api.Platform.Infrastructure;

public sealed record UploadedMediaPart(int Number, string ETag, long Size);
public sealed class MultipartMediaStore(IAmazonS3 client, PrivateMediaOptions options)
{
    public static string Key(Guid tenant, Guid asset) => $"tenants/{tenant:D}/assets/{asset:D}/original";

    public async Task<string> StartAsync(Guid tenant, Guid asset, string contentType, CancellationToken ct)
    {
        var response = await client.InitiateMultipartUploadAsync(new InitiateMultipartUploadRequest
        { BucketName = options.Bucket, Key = Key(tenant,asset), ContentType = contentType },ct);
        return response.UploadId;
    }

    public string PartUrl(Guid tenant, Guid asset, string uploadId, int number) =>
        client.GetPreSignedURL(new GetPreSignedUrlRequest
        {
            BucketName = options.Bucket, Key = Key(tenant,asset), UploadId = uploadId,
            PartNumber = number, Verb = HttpVerb.PUT, Expires = DateTime.UtcNow.AddMinutes(5)
        });

    public async Task<List<UploadedMediaPart>> PartsAsync(Guid tenant, Guid asset, string uploadId, CancellationToken ct)
    {
        var result = new List<UploadedMediaPart>();
        var request = new ListPartsRequest { BucketName = options.Bucket, Key = Key(tenant,asset), UploadId = uploadId };
        while (true)
        {
            var response = await client.ListPartsAsync(request,ct);
            result.AddRange(response.Parts.Select(p => new UploadedMediaPart(p.PartNumber.GetValueOrDefault(),p.ETag,p.Size.GetValueOrDefault())));
            if (response.IsTruncated != true) return result;
            if (result.Count > 10000) throw new InvalidDataException("Too many parts.");
            if (response.NextPartNumberMarker is not int next || next <= 0 ||
                (int.TryParse(request.PartNumberMarker, System.Globalization.NumberStyles.None,
                    System.Globalization.CultureInfo.InvariantCulture, out var previous) && next <= previous))
                throw new InvalidDataException("Invalid multipart pagination marker.");
            request.PartNumberMarker = next.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }
    }

    public async Task CompleteAsync(Guid tenant, Guid asset, string uploadId, List<UploadedMediaPart> parts, CancellationToken ct)
    {
        await client.CompleteMultipartUploadAsync(new CompleteMultipartUploadRequest
        {
            BucketName = options.Bucket, Key = Key(tenant,asset), UploadId = uploadId,
            PartETags = parts.OrderBy(p=>p.Number).Select(p => new PartETag(p.Number,p.ETag)).ToList()
        },ct);
    }

    public async Task AbortAsync(Guid tenant, Guid asset, string uploadId, CancellationToken ct) =>
        await client.AbortMultipartUploadAsync(new AbortMultipartUploadRequest
        { BucketName = options.Bucket, Key = Key(tenant,asset), UploadId = uploadId },ct);

    public async Task<long?> ObjectSizeAsync(Guid tenant, Guid asset, CancellationToken ct)
    {
        try
        {
            var response = await client.GetObjectMetadataAsync(new GetObjectMetadataRequest
            { BucketName = options.Bucket, Key = Key(tenant,asset) },ct);
            return response.ContentLength;
        }
        catch (AmazonS3Exception ex) when (ex.StatusCode == System.Net.HttpStatusCode.NotFound) { return null; }
    }
}
