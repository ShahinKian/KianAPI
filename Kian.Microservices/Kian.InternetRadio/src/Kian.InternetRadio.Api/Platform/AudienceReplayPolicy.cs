#nullable enable
namespace Kian.InternetRadio.Api.Platform;
internal static class AudienceReplayPolicy
{
    internal static bool Eligible(bool enabled,bool recording,bool catchup,bool classroom,int dvrSeconds)=>
        enabled && recording && catchup && !classroom && dvrSeconds is >=60 and <=86400;
    internal static bool WithinWindow(DateTimeOffset started,DateTimeOffset? ended,DateTimeOffset? retained,DateTimeOffset now,int seconds)=>
        seconds is >=60 and <=86400 && ended is DateTimeOffset end && retained is DateTimeOffset until &&
        started>=now.AddSeconds(-seconds) && end>started && end<=now && until>now;
    internal static bool Resource(string name,string kind)
    {
        if(!string.Equals(kind, "Audio", StringComparison.Ordinal) && !string.Equals(kind, "Video", StringComparison.Ordinal))return false;
        if(string.Equals(name, "master.m3u8", StringComparison.Ordinal))return true;
        var prefix=string.Equals(kind, "Audio", StringComparison.Ordinal)?"a":"v";
        return System.Text.RegularExpressions.Regex.IsMatch(name,"^"+prefix+"[01]_(?:index\\.m3u8|seg[0-9]{6}\\.ts)\\z",System.Text.RegularExpressions.RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));
    }
}
