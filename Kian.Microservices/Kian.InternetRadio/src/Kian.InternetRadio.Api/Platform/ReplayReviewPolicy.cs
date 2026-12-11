#nullable enable
namespace Kian.InternetRadio.Api.Platform;
internal static class ReplayReviewPolicy
{
    internal static bool ValidDeadline(DateTimeOffset? until,DateTimeOffset? retained,DateTimeOffset started,DateTimeOffset now,int seconds)=>
        seconds is >=60 and <=86400 && until is DateTimeOffset end && retained is DateTimeOffset retention &&
        end>now && end<=retention && end<=started.AddSeconds(seconds);
}
