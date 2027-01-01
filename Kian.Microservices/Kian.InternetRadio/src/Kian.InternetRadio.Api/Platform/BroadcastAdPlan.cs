namespace Kian.InternetRadio.Api.Platform;

public sealed record BroadcastAdPlan(int NetSeconds, int ReservedAdSeconds, int GrossSeconds, IReadOnlyList<BroadcastSegment> Segments);
