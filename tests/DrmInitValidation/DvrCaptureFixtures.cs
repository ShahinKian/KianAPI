using Kian.InternetRadio.Api.Platform;
internal static class DvrCaptureFixtures
{
    internal static void Run()
    {
        var n=DateTimeOffset.UtcNow;var from=n.AddSeconds(-60);
        var c=DvrCapturePolicy.Measure(new[]{new DvrCapturePolicy.Interval(from.AddSeconds(-2),from.AddSeconds(10)),
            new DvrCapturePolicy.Interval(from.AddSeconds(5),from.AddSeconds(20)),
            new DvrCapturePolicy.Interval(from.AddSeconds(40),n)},from,n);
        if(c.ObservedSeconds!=40 || c.GapSeconds!=20 || c.ValidIntervals!=3)throw new Exception("Coverage union.");
        if(DvrCapturePolicy.HasCapacity(1,8388608) || !DvrCapturePolicy.HasCapacity(0,8388608) ||
            DvrCapturePolicy.ValidLimits(8388608,67108864,67108864) || !DvrCapturePolicy.ValidLimits(8388608,75497472,67108864))
            throw new Exception("Capture quota.");
        var root=Path.GetTempPath();var a=Path.Combine(root,"snapshot");var b=Path.Combine(root,"archive");
        if(!DvrCapturePolicy.DistinctRoots(a,b) || DvrCapturePolicy.DistinctRoots(a,Path.Combine(a,"archive")) ||
            DvrCapturePolicy.DistinctRoots(a,a))throw new Exception("Root overlap.");
        Console.WriteLine("Sequential DVR capture policy fixtures passed.");
    }
}
