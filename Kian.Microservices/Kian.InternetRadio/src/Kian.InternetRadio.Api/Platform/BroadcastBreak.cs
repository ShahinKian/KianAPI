namespace Kian.InternetRadio.Api.Platform;

// All positions are in content time, never in wall-clock time.
public sealed record BroadcastBreak(int ContentOffsetSeconds, int ReservedSeconds);
