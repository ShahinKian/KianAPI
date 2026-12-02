using System.Diagnostics;
using Amazon.S3;
using Amazon.S3.Model;
using Kian.InternetRadio.DataAccess.Platform;

namespace Kian.InternetRadio.Api.Platform.Infrastructure;

public sealed class HlsTranscoder(IAmazonS3 storage, PrivateMediaOptions options)
{
    public async Task<MediaVariant> CreateAsync(MediaAsset asset, string input, CancellationToken ct)
    {
        var dir = Path.Combine(Path.GetTempPath(), "kian-hls-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var info = new ProcessStartInfo("ffmpeg") { UseShellExecute = false, RedirectStandardError = true,
                RedirectStandardOutput = true, CreateNoWindow = true, WorkingDirectory = dir };
            var args = new List<string> { "-nostdin", "-v", "error", "-protocol_whitelist", "file,pipe",
                "-i", input, "-map_metadata", "-1", "-map_chapters", "-1" };
            if (asset.ContentType.StartsWith("video/", StringComparison.Ordinal))
                args.AddRange(["-map", "0:v:0", "-map", "0:a:0?", "-vf", "scale=-2:trunc(min(720\\,ih)/2)*2",
                    "-c:v", "libx264", "-preset", "fast", "-crf", "24", "-force_key_frames", "expr:gte(t,n_forced*6)"]);
            else args.AddRange(["-map", "0:a:0", "-vn"]);
            args.AddRange(["-c:a", "aac", "-b:a", "128k", "-f", "hls", "-hls_time", "6",
                "-hls_playlist_type", "vod", "-hls_segment_filename", "seg%06d.ts", "index.m3u8"]);
            foreach (var arg in args) info.ArgumentList.Add(arg);
            using var process = Process.Start(info) ?? throw new InvalidOperationException("FFmpeg unavailable.");
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromMinutes(15));
            try
            {
                var stderr = process.StandardError.ReadToEndAsync(timeout.Token);
                var stdout = process.StandardOutput.ReadToEndAsync(timeout.Token);
                await process.WaitForExitAsync(timeout.Token);
                _ = await stderr; _ = await stdout;
                if (process.ExitCode != 0) throw new InvalidDataException("HLS encoding failed.");
            }
            finally
            {
                if (!process.HasExited) { process.Kill(entireProcessTree: true); await process.WaitForExitAsync(CancellationToken.None); }
            }
            var variant = new MediaVariant { TenantId = asset.TenantId, AssetId = asset.Id, CreatedUtc = DateTimeOffset.UtcNow };
            variant.ObjectPrefix = $"tenants/{asset.TenantId:D}/assets/{asset.Id:D}/hls/{variant.Id:D}/";
            var files = Directory.GetFiles(dir);
            if (!File.Exists(Path.Combine(dir, "index.m3u8")) || files.Length > 10000) throw new InvalidDataException("Invalid HLS output.");
            foreach (var file in files)
            {
                var name = Path.GetFileName(file);
                if (name != "index.m3u8" && !System.Text.RegularExpressions.Regex.IsMatch(name, @"^seg[0-9]{6}\.ts$"))
                    throw new InvalidDataException("Unexpected HLS file.");
                variant.SizeBytes += new FileInfo(file).Length;
                await using var stream = File.OpenRead(file);
                await storage.PutObjectAsync(new PutObjectRequest { BucketName = options.Bucket, Key = variant.ObjectPrefix + name,
                    InputStream = stream, ContentType = name.EndsWith(".ts", StringComparison.Ordinal) ? "video/mp2t" : "application/vnd.apple.mpegurl" }, ct);
            }
            return variant;
        }
        finally { Directory.Delete(dir, recursive: true); }
    }
}
