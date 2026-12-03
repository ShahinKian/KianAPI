using Amazon.S3;
using Amazon.S3.Model;
using Kian.InternetRadio.DataAccess.Platform;

namespace Kian.InternetRadio.Api.Platform.Infrastructure;

public sealed class MediaPreviewGenerator(MediaStorageRouter router)
{
    public async Task<MediaVariant?> CreateAsync(MediaAsset asset,string input,CancellationToken ct)
    {
        var video = asset.ContentType.StartsWith("video/",StringComparison.Ordinal);
        var audio = asset.ContentType.StartsWith("audio/",StringComparison.Ordinal);
        if (!video && !audio) return null;
        var dir = Path.Combine(Path.GetTempPath(),"kian-preview-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var name = video ? "thumbnail.jpg" : "waveform.png";
            var args = new List<string> { "-nostdin","-v","error","-protocol_whitelist","file,pipe" };
            if (video && asset.DurationMilliseconds > 10000) args.AddRange(["-ss","5"]);
            args.AddRange(["-i",input,"-map_metadata","-1","-map_chapters","-1"]);
            if (video)
                args.AddRange(["-map","0:v:0","-vf","scale=w=min(640\\,iw):h=-2","-frames:v","1","-q:v","3","-an",name]);
            else
                args.AddRange(["-filter_complex","[0:a:0]aformat=channel_layouts=mono,showwavespic=s=1200x240:colors=white[out]",
                    "-map","[out]","-frames:v","1",name]);
            await MediaProcessRunner.RunAsync("ffmpeg",args,dir,TimeSpan.FromMinutes(10),ct);
            var file = Path.Combine(dir,name);
            var size = new FileInfo(file).Length;
            if (size <= 0 || size > 5*1024*1024) throw new InvalidDataException("Invalid media preview.");
            var row = new MediaVariant { TenantId=asset.TenantId,AssetId=asset.Id,
                StorageLocationCode=asset.StorageLocationCode,Format=video?"Thumbnail":"Waveform",ManifestName=name,CreatedUtc=DateTimeOffset.UtcNow,SizeBytes=size };
            row.ObjectPrefix=$"tenants/{asset.TenantId:D}/assets/{asset.Id:D}/previews/{row.Id:D}/";
            var (storage,options)=router.Resolve(row.StorageLocationCode);
            await using var stream=File.OpenRead(file);
            await storage.PutObjectAsync(new PutObjectRequest { BucketName=options.Bucket,Key=row.ObjectPrefix+name,
                InputStream=stream,ContentType=video?"image/jpeg":"image/png" },ct);
            return row;
        }
        finally { Directory.Delete(dir,recursive:true); }
    }
}
