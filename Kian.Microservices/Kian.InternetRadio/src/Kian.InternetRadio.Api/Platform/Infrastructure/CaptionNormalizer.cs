using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Kian.InternetRadio.Api.Platform.Infrastructure;

public static partial class CaptionNormalizer
{
    public const int MaxBytes=1024*1024;
    [GeneratedRegex(@"^(?:(?<h>[0-9]{2,3}):)?(?<m>[0-5][0-9]):(?<s>[0-5][0-9])[.,](?<ms>[0-9]{3})$", System.Text.RegularExpressions.RegexOptions.None, 1000)]
    private static partial Regex Timestamp();
    private static long Parse(string value)
    {
        var match=Timestamp().Match(value);
        if (!match.Success) throw new InvalidDataException("Invalid caption timestamp.");
        int N(string key)=>match.Groups[key].Success?int.Parse(match.Groups[key].Value,CultureInfo.InvariantCulture):0;
        return ((N("h")*60L+N("m"))*60+N("s"))*1000+N("ms");
    }
    private static string Time(long ms)=>string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{ms/3600000:00}:{ms/60000%60:00}:{ms/1000%60:00}.{ms%1000:000}");
    public static string Normalize(string input,string format,long duration)
    {
        if (string.IsNullOrWhiteSpace(input) || Encoding.UTF8.GetByteCount(input)>MaxBytes ||
            duration<=0 || format is not ("srt" or "vtt")) throw new InvalidDataException("Invalid caption input.");
        var normalized=input.TrimStart('\uFEFF').Replace("\r\n","\n").Replace('\r','\n').Trim();
        if (string.Equals(format, "vtt", StringComparison.Ordinal))
        {
            if (!normalized.StartsWith("WEBVTT\n\n",StringComparison.Ordinal)) throw new InvalidDataException("Expected plain WebVTT header.");
            normalized=normalized[8..];
        }
        var result=new StringBuilder("WEBVTT\n\n");
        long previous=-1;
        var count=0;
        foreach(var block in Regex.Split(normalized,@"\n[ \t]*\n", System.Text.RegularExpressions.RegexOptions.None, TimeSpan.FromSeconds(1)))
        {
            var lines=block.Split('\n');
            var timing=lines[0].Contains("-->",StringComparison.Ordinal)?0:1;
            if (lines.Length<=timing+1 || ++count>10000) throw new InvalidDataException("Invalid caption cue.");
            var range=lines[timing].Split("-->",StringSplitOptions.TrimEntries);
            if(range.Length!=2) throw new InvalidDataException("Invalid caption range.");
            var start=Parse(range[0]); var end=Parse(range[1]);
            if(start<previous || end<=start || end>duration) throw new InvalidDataException("Caption outside media timeline.");
            previous=start;
            result.Append(Time(start)).Append(" --> ").Append(Time(end)).Append('\n');
            foreach(var line in lines.Skip(timing+1))
            {
                if(line.Length>2000 || line.Any(c=>char.IsControl(c)&&c!='\t') || line.Contains("-->",StringComparison.Ordinal))
                    throw new InvalidDataException("Invalid caption text.");
                result.Append(line.Replace("&","&amp;",StringComparison.Ordinal).Replace("<","&lt;",StringComparison.Ordinal)
                    .Replace(">","&gt;",StringComparison.Ordinal)).Append('\n');
            }
            result.Append('\n');
        }
        var output=result.ToString();
        if(Encoding.UTF8.GetByteCount(output)>MaxBytes) throw new InvalidDataException("Caption exceeds limit.");
        return output;
    }
}
