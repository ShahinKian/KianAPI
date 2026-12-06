using System.Diagnostics.Metrics;

namespace Kian.InternetRadio.Api.Platform;

// Low-cardinality process metrics. No tenant, user, path, credential or lease labels.
internal static class LivePlatformMetrics
{
    private static readonly Meter Meter=new("Kian.Live","1.0");
    private static readonly Counter<long> Probes=Meter.CreateCounter<long>("kian.live.probe.ended");
    private static readonly Histogram<double> Duration=Meter.CreateHistogram<double>("kian.live.probe.duration","ms");
    private static readonly Counter<long> Sweeps=Meter.CreateCounter<long>("kian.live.cleanup");
    private static readonly Counter<long> Iterations=Meter.CreateCounter<long>("kian.live.scheduler.iterations");
    internal static void ProbeEnded(string reason,double milliseconds)
    {
        Probes.Add(1,new KeyValuePair<string,object?>("outcome",reason));
        Duration.Record(milliseconds,new KeyValuePair<string,object?>("outcome",reason));
    }
    internal static void Cleanup(string kind,string outcome)=>Sweeps.Add(1,new KeyValuePair<string,object?>("kind",kind),new KeyValuePair<string,object?>("outcome",outcome));
    internal static void Iteration(string outcome)=>Iterations.Add(1,new KeyValuePair<string,object?>("outcome",outcome));
}
