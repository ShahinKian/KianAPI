using System.Globalization;
using System.Text;
using Kian.InternetRadio.DataAccess.Platform;

namespace Kian.InternetRadio.Api.Platform.Infrastructure;

public static class VideoWatermarkFilter
{
    public static bool Valid(MediaWatermarkPolicy policy) =>
        policy.Position is ("TopLeft" or "TopRight" or "BottomLeft" or "BottomRight") &&
        policy.OpacityPercent is >=15 and <=100 && policy.Text is not null &&
        policy.Text.Length<=100 && policy.LogoWidthPercent is >=5 and <=30 && (!policy.Enabled || policy.LogoAssetId.HasValue || !string.IsNullOrWhiteSpace(policy.Text)) &&
        !policy.Text.Any(char.IsControl);

    public static string LogoGraph(MediaWatermarkPolicy policy,int width,int height,string baseFilter)
    {
        if(!policy.Enabled || !Valid(policy) || !policy.LogoAssetId.HasValue) throw new InvalidDataException("Invalid logo policy.");
        var w=Math.Max(2,width*policy.LogoWidthPercent/100/2*2);
        var h=Math.Max(2,height/4/2*2);
        var alpha=(policy.OpacityPercent/100d).ToString("0.00",CultureInfo.InvariantCulture);
        var x=policy.Position.EndsWith("Left",StringComparison.Ordinal)?"W*0.03":"W-w-W*0.03";
        var y=policy.Position.StartsWith("Top",StringComparison.Ordinal)?"H*0.03":"H-h-H*0.03";
        return string.Create(System.Globalization.CultureInfo.InvariantCulture, $"[0:v:0]{baseFilter}[base];[1:v:0]scale={w}:{h}:force_original_aspect_ratio=decrease,format=rgba,colorchannelmixer=aa={alpha}[logo];[base][logo]overlay=x={x}:y={y}:eof_action=repeat[out]");
    }

    public static async Task<string> BuildAsync(MediaWatermarkPolicy policy,string directory,CancellationToken ct)
    {
        if(!policy.Enabled || !Valid(policy)) throw new InvalidDataException("Invalid watermark policy.");
        await File.WriteAllTextAsync(Path.Combine(directory,"watermark.txt"),policy.Text,new UTF8Encoding(false),ct);
        // Keep user text out of FFmpeg filter syntax and disable expansion.
        var left=policy.Position.EndsWith("Left",StringComparison.Ordinal);
        var top=policy.Position.StartsWith("Top",StringComparison.Ordinal);
        var alpha=(policy.OpacityPercent/100d).ToString("0.00",CultureInfo.InvariantCulture);
        return "drawtext=textfile=watermark.txt:expansion=none:font=Sans:fontsize=h/28:"+
            $"fontcolor=white@{alpha}:box=1:boxcolor=black@0.35:boxborderw=5:x={(left?"w*0.03":"w-tw-w*0.03")}:y={(top?"h*0.03":"h-th-h*0.03")}";
    }
}
