namespace Kian.InternetRadio.Api.Platform;

public sealed record BroadcastSegment(string Kind, int ContentOffsetSeconds, int StartOffsetSeconds, int DurationSeconds);
