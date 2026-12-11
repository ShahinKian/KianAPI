namespace Kian.InternetRadio.Api.Platform;

// A longer fixed transport expiry requires a separately supervised gateway.
// Never extend a MediaMTX transport lease in SQL alone.
internal static class PublisherWindowPolicy
{
    internal const int DefaultSeconds=30;
    internal const int SupervisedMaximumSeconds=3600;
    internal static bool Valid(int seconds,bool connected,bool supervised)=>
        seconds>=DefaultSeconds && seconds<=(supervised && connected?SupervisedMaximumSeconds:DefaultSeconds);
    internal static DateTimeOffset Deadline(DateTimeOffset now,DateTimeOffset credentialExpiry,int seconds)
    {
        if(seconds is <DefaultSeconds or >SupervisedMaximumSeconds)throw new ArgumentOutOfRangeException(nameof(seconds));
        var end=now.AddSeconds(seconds);
        return end<credentialExpiry?end:credentialExpiry;
    }
}
