using Amazon.S3;
using Amazon.S3.Model;

namespace Kian.InternetRadio.Api.Platform.Infrastructure;

public sealed record PrivateMediaOptions(string Bucket);
public interface IPrivateMediaStore
{
    Task<string> UploadAsync(Guid tenant, Guid asset, Stream body, string contentType, CancellationToken ct);
    string CreateReadUrl(Guid tenant, Guid asset, TimeSpan lifetime);
}

public sealed class S3MediaStore(IAmazonS3 client, PrivateMediaOptions options) : IPrivateMediaStore
{
    private static string Key(Guid tenant, Guid asset)
    {
        if (tenant == Guid.Empty) throw new ArgumentException("Invalid media identity.", nameof(tenant));
        if (asset == Guid.Empty) throw new ArgumentException("Invalid media identity.", nameof(asset));
        return $"tenants/{tenant:D}/assets/{asset:D}/original";
    }

    public async Task<string> UploadAsync(Guid tenant, Guid asset, Stream body, string contentType, CancellationToken ct)
    {
        var key = Key(tenant, asset);
        await client.PutObjectAsync(new PutObjectRequest
        {
            BucketName = options.Bucket, Key = key, InputStream = body, ContentType = contentType,
            AutoCloseStream = false
        }, ct);
        return key;
    }

    internal async Task<bool> VerifyAsync(Guid tenant,Guid asset,long length,string sha256,CancellationToken ct)
    {
        using var response=await client.GetObjectAsync(new GetObjectRequest{BucketName=options.Bucket,Key=Key(tenant,asset)},ct);
        if(response.ContentLength!=length)return false;
        using var hash=System.Security.Cryptography.IncrementalHash.CreateHash(System.Security.Cryptography.HashAlgorithmName.SHA256);
        var buffer=new byte[65536];long total=0;int n;
        while((n=await response.ResponseStream.ReadAsync(buffer.AsMemory(),ct))!=0)
        {
            total+=n;
            if(total>length)return false;
            hash.AppendData(buffer,0,n);
        }
        return total==length && string.Equals(Convert.ToHexString(hash.GetHashAndReset()),sha256,StringComparison.OrdinalIgnoreCase);
    }

    public string CreateReadUrl(Guid tenant, Guid asset, TimeSpan lifetime)
    {
        if (lifetime <= TimeSpan.Zero || lifetime > TimeSpan.FromMinutes(15)) throw new ArgumentOutOfRangeException(nameof(lifetime));
        return client.GetPreSignedURL(new GetPreSignedUrlRequest
        {
            BucketName = options.Bucket, Key = Key(tenant, asset), Verb = HttpVerb.GET,
            Expires = DateTime.UtcNow.Add(lifetime)
        });
    }
}
