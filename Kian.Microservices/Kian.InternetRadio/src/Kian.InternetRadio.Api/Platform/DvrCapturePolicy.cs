#nullable enable
namespace Kian.InternetRadio.Api.Platform;

// Bounded sequential capture, not a promise of uninterrupted media timestamps.
internal static class DvrCapturePolicy
{
    internal const int CaptureSeconds=12;
    internal const int ClaimSeconds=25;
    internal const int RequiredPublisherSeconds=28;
    internal const long MaximumGenerationBytes=8388608;
    internal static bool ValidLimits(long tenantBytes,long freeBytes,long minimumFreeBytes)=>
        tenantBytes is >=MaximumGenerationBytes and <=1099511627776 &&
        minimumFreeBytes is >=67108864 and <=1099511627776 &&
        freeBytes>=minimumFreeBytes && freeBytes-minimumFreeBytes>=MaximumGenerationBytes;
    internal static bool HasCapacity(long used,long limit)=>used>=0 && limit>=MaximumGenerationBytes && used<=limit-MaximumGenerationBytes;
    internal static bool DistinctRoots(string snapshot,string archive)
    {
        if(!Path.IsPathFullyQualified(snapshot)||!Path.IsPathFullyQualified(archive))return false;
        var a=Path.TrimEndingDirectorySeparator(Path.GetFullPath(snapshot));
        var b=Path.TrimEndingDirectorySeparator(Path.GetFullPath(archive));
        var comparison=OperatingSystem.IsWindows()?StringComparison.OrdinalIgnoreCase:StringComparison.Ordinal;
        return !a.Equals(b,comparison)&&!a.StartsWith(Path.EndsInDirectorySeparator(b)?b:b+Path.DirectorySeparatorChar,comparison)&&
            !b.StartsWith(Path.EndsInDirectorySeparator(a)?a:a+Path.DirectorySeparatorChar,comparison);
    }
    internal sealed record Interval(DateTimeOffset Start,DateTimeOffset End);
    internal sealed record Coverage(double ObservedSeconds,double GapSeconds,int ValidIntervals);
    internal static Coverage Measure(IEnumerable<Interval> intervals,DateTimeOffset from,DateTimeOffset to)
    {
        if(to<=from || to-from>TimeSpan.FromDays(1))throw new ArgumentException("Invalid coverage window.", nameof(to));
        var cursor=from;double observed=0;var count=0;
        foreach(var i in intervals.Where(x=>x.End>x.Start && x.End>from && x.Start<to).OrderBy(x=>x.Start).ThenBy(x=>x.End))
        {
            count++;
            var start=i.Start>cursor?i.Start:cursor;
            var end=i.End<to?i.End:to;
            if(end<=start)continue;
            observed+=(end-start).TotalSeconds;cursor=end;
        }
        return new Coverage(observed,Math.Max(0,(to-from).TotalSeconds-observed),count);
    }
}
