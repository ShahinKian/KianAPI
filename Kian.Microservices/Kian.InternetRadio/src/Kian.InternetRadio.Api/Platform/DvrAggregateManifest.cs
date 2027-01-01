#nullable enable
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Kian.InternetRadio.Api.Platform;

// Immutable, bounded VOD-style playlist of independently captured excerpts.
internal static class DvrAggregateManifest
{
    internal const int MaxRecordings=12;
    internal sealed record Segment(string Name,decimal Duration);
    internal sealed record Recording(Guid Id,DateTimeOffset StartedUtc,IReadOnlyList<Segment> Segments);
    internal static IReadOnlyList<Segment>? Parse(string text,string kind)
    {
        if(text.Length is <1 or >32768 || text.Contains('\0') || kind is not ("Audio" or "Video"))return null;
        var lines=text.Replace("\r\n","\n").Split('\n').Select(x=>x.Trim()).Where(x=>x.Length>0).ToArray();
        if(lines.Length<4 || !string.Equals(lines[0], "#EXTM3U", StringComparison.Ordinal) || !string.Equals(lines[^1], "#EXT-X-ENDLIST", StringComparison.Ordinal))return null;
        var prefix=string.Equals(kind, "Audio", StringComparison.Ordinal)?"a0":"v0";
        var segments=new List<Segment>();var seen=new HashSet<string>(StringComparer.Ordinal);decimal? duration=null;
        foreach(var line in lines.Skip(1).SkipLast(1))
        {
            if(line.StartsWith("#EXTINF:",StringComparison.Ordinal))
            {
                if(duration!=null || !line.EndsWith(',') ||
                    !decimal.TryParse(line.AsSpan(8,line.Length-9),NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out var d) || d<=0 || d>10)return null;
                duration=d;continue;
            }
            if(line.StartsWith('#'))
            {
                if(duration!=null)return null;
                if(string.Equals(line, "#EXT-X-INDEPENDENT-SEGMENTS", StringComparison.Ordinal) || string.Equals(line, "#EXT-X-PLAYLIST-TYPE:VOD", StringComparison.Ordinal) || string.Equals(line, "#EXT-X-PLAYLIST-TYPE:EVENT", StringComparison.Ordinal) ||
                    Regex.IsMatch(line,@"\A#EXT-X-(VERSION|TARGETDURATION|MEDIA-SEQUENCE):[0-9]{1,9}\z",RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, TimeSpan.FromSeconds(1)))continue;
                return null;
            }
            if(duration==null || !Regex.IsMatch(line,"\\A"+prefix+@"_seg[0-9]{6}\.ts\z",RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1)) ||
                !seen.Add(line) || segments.Count>=6)return null;
            segments.Add(new Segment(line,duration.Value));duration=null;
        }
        return duration==null && segments.Count is >=3 and <=6?segments:null;
    }
    internal static string? Build(IReadOnlyList<Recording> recordings)
    {
        if(recordings.Count is <1 or >MaxRecordings || recordings.Select(x=>x.Id).Distinct().Count()!=recordings.Count ||
            recordings.Any(x=>x.Id==Guid.Empty || x.Segments.Count is <3 or >6 ||
                x.Segments.Select(s=>s.Name).Distinct(StringComparer.Ordinal).Count()!=x.Segments.Count ||
                x.Segments.Any(s=>s.Duration<=0 || s.Duration>10 || !Regex.IsMatch(s.Name,@"\A[av]0_seg[0-9]{6}\.ts\z",RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1)))))return null;
        var ordered=recordings.OrderBy(x=>x.StartedUtc).ThenBy(x=>x.Id).ToArray();
        var maximum=ordered.SelectMany(x=>x.Segments).Max(x=>x.Duration);
        var result=new StringBuilder("#EXTM3U\n#EXT-X-VERSION:3\n#EXT-X-PLAYLIST-TYPE:VOD\n#EXT-X-MEDIA-SEQUENCE:0\n");
        result.Append("#EXT-X-TARGETDURATION:").Append(decimal.Ceiling(maximum).ToString(CultureInfo.InvariantCulture)).Append('\n');
        for(var i=0;i<ordered.Length;i++)
        {
            var r=ordered[i];if(i>0)result.Append("#EXT-X-DISCONTINUITY\n");
            foreach(var segment in r.Segments)
                result.Append("#EXTINF:").Append(segment.Duration.ToString("0.#########",CultureInfo.InvariantCulture)).Append(",\n")
                    .Append(r.Id.ToString("D")).Append('/').Append(segment.Name).Append('\n');
        }
        return result.Append("#EXT-X-ENDLIST\n").ToString();
    }
}
