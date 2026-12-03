using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Amazon.S3;
using Amazon.S3.Model;
using Kian.InternetRadio.DataAccess.Platform;

namespace Kian.InternetRadio.Api.Platform.Infrastructure;

public sealed class HlsTranscoder(IAmazonS3 storage, PrivateMediaOptions options, IConfiguration config)
{
    private static string Number(int n) => n.ToString(CultureInfo.InvariantCulture);

    public async Task<MediaVariant> CreateAsync(MediaAsset asset, string input, CancellationToken ct, long byteBudget = long.MaxValue)
    {
        var dir = Path.Combine(Path.GetTempPath(), "kian-hls-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var variant = new MediaVariant { TenantId = asset.TenantId, AssetId = asset.Id, CreatedUtc = DateTimeOffset.UtcNow };
        variant.ObjectPrefix = $"tenants/{asset.TenantId:D}/assets/{asset.Id:D}/hls/{variant.Id:D}/";
        var uploaded = new List<string>();
        try
        {
            if (asset.ContentType.StartsWith("video/", StringComparison.Ordinal))
            {
                var profiles = HlsRenditionProfile.Select(asset.Width ?? 0, asset.Height ?? 0,
                    Math.Clamp(config.GetValue("MediaWorker:MaxVideoHeight",1080),360,1080));
                var master = new StringBuilder("#EXTM3U\n#EXT-X-VERSION:3\n#EXT-X-INDEPENDENT-SEGMENTS\n");
                foreach (var profile in profiles)
                {
                    var folder = "v" + Number(profile.Height);
                    var output = Path.Combine(dir,folder);
                    Directory.CreateDirectory(output);
                    await EncodeAsync(input,output,profile,ct);
                    await UploadPlaylistAsync(output,folder + "/",variant,uploaded,ct,byteBudget);
                    Directory.Delete(output,recursive:true);
                    master.Append("#EXT-X-STREAM-INF:BANDWIDTH=").Append(Number(profile.Bandwidth))
                        .Append(",RESOLUTION=").Append(Number(profile.Width)).Append('x').Append(Number(profile.Height))
                        .Append('\n').Append(folder).Append("/index.m3u8\n");
                }
                variant.Height = profiles.Max(p => p.Height);
                variant.ManifestName = "master.m3u8";
                var masterFile = Path.Combine(dir,variant.ManifestName);
                await File.WriteAllTextAsync(masterFile,master.ToString(),ct);
                await UploadFileAsync(masterFile,variant.ManifestName,variant,uploaded,ct,byteBudget);
            }
            else
            {
                await EncodeAsync(input,dir,null,ct);
                await UploadPlaylistAsync(dir,"",variant,uploaded,ct,byteBudget);
            }
            return variant;
        }
        catch
        {
            using var cleanup = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            foreach (var key in uploaded)
            {
                try { await storage.DeleteObjectAsync(new DeleteObjectRequest { BucketName=options.Bucket, Key=key },cleanup.Token); }
                catch { if (cleanup.IsCancellationRequested) break; }
            }
            throw;
        }
        finally { Directory.Delete(dir,recursive:true); }
    }

    private async Task EncodeAsync(string input,string directory,HlsRenditionProfile? profile,CancellationToken ct)
    {
        var args = new List<string> { "-nostdin","-v","error","-protocol_whitelist","file,pipe",
            "-noautorotate","-i",input,"-map_metadata","-1","-map_chapters","-1" };
        if (profile is not null)
        {
            args.AddRange(["-map","0:v:0","-map","0:a:0?","-vf",
                $"scale={Number(profile.Width)}:{Number(profile.Height)},setsar=1",
                "-c:v","libx264","-pix_fmt","yuv420p","-preset","fast",
                "-b:v",Number(profile.VideoKbps)+"k","-maxrate",Number(profile.VideoKbps)+"k",
                "-bufsize",Number(profile.VideoKbps*2)+"k","-sc_threshold","0",
                "-force_key_frames","expr:gte(t,n_forced*6)"]);
        }
        else args.AddRange(["-map","0:a:0","-vn"]);
        args.AddRange(["-c:a","aac","-b:a","128k","-f","hls","-hls_time","6","-hls_playlist_type","vod",
            "-hls_flags","independent_segments","-hls_segment_filename","seg%06d.ts","index.m3u8"]);
        await MediaProcessRunner.RunAsync("ffmpeg",args,directory,
            TimeSpan.FromMinutes(Math.Clamp(config.GetValue("MediaWorker:EncodeTimeoutMinutes",120),15,720)),ct);
    }

    private async Task UploadPlaylistAsync(string directory,string relative,MediaVariant variant,List<string> uploaded,CancellationToken ct,long byteBudget)
    {
        var files = Directory.GetFiles(directory);
        if (!File.Exists(Path.Combine(directory,"index.m3u8")) || files.Length > 20000)
            throw new InvalidDataException("Invalid HLS output.");
        foreach (var file in files)
        {
            var name = Path.GetFileName(file);
            if (name != "index.m3u8" && !Regex.IsMatch(name,@"^seg[0-9]{6}\.ts$"))
                throw new InvalidDataException("Unexpected HLS file.");
            await UploadFileAsync(file,relative+name,variant,uploaded,ct,byteBudget);
        }
    }

    private async Task UploadFileAsync(string file,string relative,MediaVariant variant,List<string> uploaded,CancellationToken ct,long byteBudget)
    {
        var length = new FileInfo(file).Length;
        if (length > byteBudget - variant.SizeBytes) throw new InvalidDataException("Derivative reservation exhausted.");
        var key = variant.ObjectPrefix+relative;
        await using var stream = File.OpenRead(file);
        await storage.PutObjectAsync(new PutObjectRequest { BucketName=options.Bucket,Key=key,InputStream=stream,
            ContentType=relative.EndsWith(".ts",StringComparison.Ordinal) ? "video/mp2t" : "application/vnd.apple.mpegurl" },ct);
        uploaded.Add(key);
        variant.SizeBytes += length;
    }
}
