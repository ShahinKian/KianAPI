using Amazon.S3;
using Amazon.S3.Model;
using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;
using System.Security.Cryptography;

namespace Kian.InternetRadio.Api.Platform.Infrastructure;

public static class ReplicaMultipartTransfer
{
    public const int PartBytes=32*1024*1024;
    private static IQueryable<MediaReplica> Owned(MediaAssetDbContext db,MediaReplica row) =>
        db.Replicas.Where(x=>x.Id==row.Id && x.Status=="Copying" && x.LeaseId==row.LeaseId &&
            x.LeaseUntilUtc>DateTimeOffset.UtcNow);

    public static async Task UploadAsync(MediaAssetDbContext db,MediaReplica row,MediaStorageTarget target,
        string key,string contentType,FileStream input,CancellationToken ct)
    {
        var uploadId=row.MultipartUploadId;
        List<PartETag> completed=[];
        if(uploadId is not null)
        {
            try { completed=await ExistingAsync(target,key,uploadId,ct); }
            catch(AmazonS3Exception ex) when(ex.ErrorCode=="NoSuchUpload")
            {
                if(await Owned(db,row).ExecuteUpdateAsync(s=>s.SetProperty(x=>x.MultipartUploadId,(string?)null)
                    .SetProperty(x=>x.CompletedParts,0),ct)!=1) throw new InvalidOperationException("Replica lease lost.");
                uploadId=null;
            }
        }
        if(uploadId is null)
        {
            var started=await target.Client.InitiateMultipartUploadAsync(new InitiateMultipartUploadRequest
                { BucketName=target.Options.Bucket,Key=key,ContentType=contentType },ct);
            uploadId=started.UploadId;
            if(string.IsNullOrWhiteSpace(uploadId) || uploadId.Length>1024) throw new InvalidDataException("Invalid upload ID.");
            if(await Owned(db,row).ExecuteUpdateAsync(s=>s.SetProperty(x=>x.MultipartUploadId,uploadId)
                .SetProperty(x=>x.CompletedParts,0),ct)!=1)
                throw new InvalidOperationException("Replica lease lost.");
        }
        var count=checked((int)((input.Length+PartBytes-1)/PartBytes));
        var buffer=new byte[PartBytes];
        var parts=new List<PartETag>(count);
        for(var number=1;number<=count;number++)
        {
            ct.ThrowIfCancellationRequested();
            var size=(int)Math.Min(PartBytes,input.Length-(long)(number-1)*PartBytes);
            await input.ReadExactlyAsync(buffer.AsMemory(0,size),ct);
            // Only reuse a part whose ETag matches the local MD5. Encrypted/non-MD5
            // S3 implementations simply reupload the part instead of trusting it.
            var expected=Convert.ToHexString(MD5.HashData(buffer.AsSpan(0,size)));
            var prior=completed.FirstOrDefault(x=>x.PartNumber==number);
            if(prior is not null && string.Equals(prior.ETag.Trim('"'),expected,StringComparison.OrdinalIgnoreCase))
                parts.Add(prior);
            else
            {
                using var body=new MemoryStream(buffer,0,size,writable:false);
                var result=await target.Client.UploadPartAsync(new UploadPartRequest
                { BucketName=target.Options.Bucket,Key=key,UploadId=uploadId,PartNumber=number,PartSize=size,InputStream=body },ct);
                parts.Add(new PartETag(number,result.ETag));
            }
            if(await Owned(db,row).ExecuteUpdateAsync(s=>s.SetProperty(x=>x.CompletedParts,number),ct)!=1)
                throw new InvalidOperationException("Replica lease lost.");
        }
        if(!await Owned(db,row).AnyAsync(ct)) throw new InvalidOperationException("Replica lease lost.");
        await target.Client.CompleteMultipartUploadAsync(new CompleteMultipartUploadRequest
            { BucketName=target.Options.Bucket,Key=key,UploadId=uploadId,PartETags=parts },ct);
    }
    private static async Task<List<PartETag>> ExistingAsync(MediaStorageTarget target,string key,string uploadId,CancellationToken ct)
    {
        var result=new List<PartETag>();
        var request=new ListPartsRequest { BucketName=target.Options.Bucket,Key=key,UploadId=uploadId };
        while(true)
        {
            var page=await target.Client.ListPartsAsync(request,ct);
            result.AddRange(page.Parts.Select(p=>new PartETag(p.PartNumber.GetValueOrDefault(),p.ETag)));
            if(result.Count>640) throw new InvalidDataException("Too many replica parts.");
            if(page.IsTruncated!=true) return result;
            if(page.NextPartNumberMarker is not int next || next<=0 ||
                (int.TryParse(request.PartNumberMarker,out var previous) && next<=previous))
                throw new InvalidDataException("Invalid part pagination.");
            request.PartNumberMarker=next.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }
    }
}
