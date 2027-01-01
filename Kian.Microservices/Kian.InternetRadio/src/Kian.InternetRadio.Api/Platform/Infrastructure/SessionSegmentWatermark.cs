using Kian.InternetRadio.DataAccess.Platform;
using System.Text.RegularExpressions;

namespace Kian.InternetRadio.Api.Platform.Infrastructure;

// Optional bounded per-segment encoding. Never fall back to clear video on failure.
public sealed class SessionSegmentWatermark(IConfiguration config) : IDisposable
{
    private readonly SemaphoreSlim slots=new(Math.Clamp(config.GetValue("MediaProtection:WatermarkConcurrency",2),1,8));
    public async Task<byte[]?> RenderAsync(byte[] input,PlaybackSession session,string segment,CancellationToken ct)
    {
        if(session.WatermarkCode is not {Length:32} code || !code.All(char.IsAsciiHexDigit) ||
            session.WatermarkOpacityPercent is not (>=15 and <=70) ||
            session.WatermarkMoveIntervalSeconds is not (>=10 and <=60) ||
            input.Length is <=0 or >33554432 || !Regex.IsMatch(segment,@"^seg[0-9]{6}\.ts$", System.Text.RegularExpressions.RegexOptions.None, TimeSpan.FromSeconds(1)))
            throw new InvalidDataException("Invalid watermark input.");
        if(!await slots.WaitAsync(0,ct)) return null;
        string? directory=null;
        try
        {
            directory=Path.Combine(Path.GetFullPath(config["MediaProtection:Workspace"]??Path.GetTempPath()),
                "kian-session-"+Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            await File.WriteAllBytesAsync(Path.Combine(directory,"input.ts"),input,ct);
            var sequence=int.Parse(segment.AsSpan(3,6),System.Globalization.CultureInfo.InvariantCulture);
            var corner=(sequence*6/session.WatermarkMoveIntervalSeconds.Value)%4;
            var x=corner is 0 or 3?"16":"w-tw-16";
            var y=corner is 0 or 2?"16":"h-th-16";
            var opacity=(session.WatermarkOpacityPercent.Value/100d).ToString("0.00",System.Globalization.CultureInfo.InvariantCulture);
            var filter=$"drawtext=text={code}:expansion=none:fontsize=max(12\\,h/36):fontcolor=white@{opacity}:box=1:boxcolor=black@0.25:x={x}:y={y}";
            await MediaProcessRunner.RunAsync(config["MediaProtection:FfmpegPath"]??"ffmpeg",
                new[]{"-nostdin","-hide_banner","-loglevel","error","-protocol_whitelist","file,pipe","-copyts","-i","input.ts",
                    "-map","0:v:0","-map","0:a?","-vf",filter,"-c:v","libx264","-preset","veryfast",
                    "-threads","2","-filter_threads","1","-pix_fmt","yuv420p","-c:a","copy","-mpegts_copyts","1",
                    "-muxdelay","0","-muxpreload","0","-f","mpegts","output.ts"},directory,TimeSpan.FromSeconds(30),ct);
            var output=Path.Combine(directory,"output.ts");
            var length=new FileInfo(output).Length;
            if(length<=0 || length>33554432) throw new InvalidDataException("Watermarked segment exceeds budget.");
            return await File.ReadAllBytesAsync(output,ct);
        }
        finally
        {
            try { if(directory is not null && Directory.Exists(directory)) Directory.Delete(directory,true); }
            finally { slots.Release(); }
        }
    }
    public void Dispose()=>slots.Dispose();
}
