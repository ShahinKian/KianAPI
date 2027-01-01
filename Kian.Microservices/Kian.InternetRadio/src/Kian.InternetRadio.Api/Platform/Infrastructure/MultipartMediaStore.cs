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

    internal const int ServerPartSize=16*1024*1024;
    internal static long ExpectedPart(long length,int number)
    {
        if(length<=0 || length>2L*1024*1024*1024 || number<1 || number>(length+ServerPartSize-1)/ServerPartSize)
            throw new ArgumentOutOfRangeException(nameof(number));
        return Math.Min(ServerPartSize,length-(number-1L)*ServerPartSize);
    }
    // Server-owned multipart upload, never exposed through the client signing API.
    // Retry a part only inside the same upload; final integrity is verified by full readback.
    internal async Task UploadServerAsync(Guid tenant,Guid asset,string type,Stream source,long length,CancellationToken ct)
    {
        if(!source.CanSeek || source.Length!=length || length<=0 || length>2L*1024*1024*1024)throw new ArgumentException("Invalid capture stream.", nameof(source));
        source.Position=0;
        var id=await StartAsync(tenant,asset,type,ct);
        var parts=new List<UploadedMediaPart>();
        var buffer=new byte[ServerPartSize];
        try
        {
            for(int number=1;number<=(length+ServerPartSize-1)/ServerPartSize;number++)
            {
                var count=(int)ExpectedPart(length,number);
                await source.ReadExactlyAsync(buffer.AsMemory(0,count),ct);
                for(int attempt=0;attempt<3;attempt++)
                {
                    using var part=new MemoryStream(buffer,0,count,false);
                    try
                    {
                        var response=await client.UploadPartAsync(new UploadPartRequest
                        {BucketName=options.Bucket,Key=Key(tenant,asset),UploadId=id,PartNumber=number,PartSize=count,InputStream=part},ct);
                        if(string.IsNullOrWhiteSpace(response.ETag))throw new InvalidDataException("Missing part ETag.");
                        parts.Add(new(number,response.ETag,count));break;
                    }
                    catch(AmazonS3Exception ex) when(attempt<2 && ((int)ex.StatusCode>=500 || (int)ex.StatusCode==429))
                    {await Task.Delay(TimeSpan.FromSeconds(attempt+1),ct);}
                }
            }
            if(source.ReadByte()!=-1)throw new InvalidDataException("Capture length changed.");
            await CompleteAsync(tenant,asset,id,parts,ct);
        }
        catch
        {
            // Complete may have succeeded despite a lost response. Never delete an original.
            using var cleanup=new CancellationTokenSource(TimeSpan.FromSeconds(10));
            try{await AbortAsync(tenant,asset,id,cleanup.Token);}catch{/* bucket lifecycle expires incomplete uploads */}
            throw;
        }
    }

    // Persisted upload ID is server-owned. S3 is authoritative for completed parts.
    internal async Task ResumeServerAsync(Guid tenant,Guid asset,string id,Stream source,long length,CancellationToken ct)
    {
        if(!source.CanSeek || source.Length!=length || length<=0 || length>2L*1024*1024*1024)throw new ArgumentException("Invalid capture stream.", nameof(source));
        var parts=await PartsAsync(tenant,asset,id,ct);
        if(!ValidServerParts(parts,length))throw new InvalidDataException("Invalid persisted multipart parts.");
        var completed=parts.ToDictionary(x=>x.Number);
        var buffer=new byte[ServerPartSize];
        for(int number=1;number<=(length+ServerPartSize-1)/ServerPartSize;number++)
        {
            if(completed.ContainsKey(number))continue;
            var count=(int)ExpectedPart(length,number);
            source.Position=(number-1L)*ServerPartSize;
            await source.ReadExactlyAsync(buffer.AsMemory(0,count),ct);
            for(int attempt=0;attempt<3;attempt++)
            {
                using var part=new MemoryStream(buffer,0,count,false);
                try
                {
                    var response=await client.UploadPartAsync(new UploadPartRequest
                    {BucketName=options.Bucket,Key=Key(tenant,asset),UploadId=id,PartNumber=number,PartSize=count,InputStream=part},ct);
                    if(string.IsNullOrWhiteSpace(response.ETag))throw new InvalidDataException("Missing part ETag.");
                    parts.Add(new(number,response.ETag,count));break;
                }
                catch(AmazonS3Exception ex) when(attempt<2 && ((int)ex.StatusCode>=500 || (int)ex.StatusCode==429))
                {await Task.Delay(TimeSpan.FromSeconds(attempt+1),ct);}
            }
        }
        await CompleteAsync(tenant,asset,id,parts,ct);
    }
    internal static bool ValidServerParts(List<UploadedMediaPart> parts,long length)
    {
        if(length<=0 || length>2L*1024*1024*1024 || parts.Count>128)return false;
        var count=(length+ServerPartSize-1)/ServerPartSize;
        return parts.Select(p=>p.Number).Distinct().Count()==parts.Count &&
            parts.All(p=>p.Number>=1 && p.Number<=count && !string.IsNullOrWhiteSpace(p.ETag) && p.Size==ExpectedPart(length,p.Number));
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
