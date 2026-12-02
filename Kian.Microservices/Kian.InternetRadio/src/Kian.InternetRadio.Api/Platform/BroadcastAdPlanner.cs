namespace Kian.InternetRadio.Api.Platform;

// All positions are in content time, never in wall-clock time.
public sealed record BroadcastBreak(int ContentOffsetSeconds, int ReservedSeconds);
public sealed record BroadcastSegment(string Kind, int ContentOffsetSeconds, int StartOffsetSeconds, int DurationSeconds);
public sealed record BroadcastAdPlan(int NetSeconds, int ReservedAdSeconds, int GrossSeconds, IReadOnlyList<BroadcastSegment> Segments);

public static class BroadcastAdPlanner
{
    public static BroadcastAdPlan Create(int netSeconds, int intervalSeconds, int breakSeconds,
        bool preRoll, bool postRoll, int minContentSeconds, int maxBreaks)
    {
        if (netSeconds is < 1 or > 86400 || intervalSeconds is < 0 or > 86400 ||
            (intervalSeconds > 0 && intervalSeconds < 60) || breakSeconds is < 1 or > 600 ||
            minContentSeconds < 0 || maxBreaks is < 0 or > 100)
            throw new ArgumentOutOfRangeException(nameof(netSeconds));
        var breaks = new List<BroadcastBreak>();
        if (preRoll && breaks.Count < maxBreaks) breaks.Add(new(0, breakSeconds));
        if (intervalSeconds > 0 && netSeconds >= minContentSeconds)
            for (var offset = intervalSeconds; offset < netSeconds && breaks.Count < maxBreaks; offset += intervalSeconds)
                breaks.Add(new(offset, breakSeconds));
        if (postRoll && breaks.Count < maxBreaks) breaks.Add(new(netSeconds, breakSeconds));
        var segments = new List<BroadcastSegment>();
        var content = 0;
        var clock = 0;
        foreach (var item in breaks)
        {
            if (item.ContentOffsetSeconds > content)
            {
                var length = item.ContentOffsetSeconds - content;
                segments.Add(new("Recorded", content, clock, length));
                clock += length;
                content += length;
            }
            segments.Add(new("AdBreak", content, clock, item.ReservedSeconds));
            clock += item.ReservedSeconds;
        }
        if (content < netSeconds)
        {
            segments.Add(new("Recorded", content, clock, netSeconds - content));
            clock += netSeconds - content;
        }
        return new(netSeconds, clock - netSeconds, clock, segments);
    }
}
