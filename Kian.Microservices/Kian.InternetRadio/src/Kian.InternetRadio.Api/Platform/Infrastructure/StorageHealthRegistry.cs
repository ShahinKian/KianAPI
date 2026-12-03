using System.Collections.Concurrent;

namespace Kian.InternetRadio.Api.Platform.Infrastructure;

public sealed record StorageHealthSnapshot(string Code,string State,int ConsecutiveFailures,DateTimeOffset? LastSuccessUtc,
    DateTimeOffset? LastFailureUtc,DateTimeOffset? OpenUntilUtc,long? ProbeMilliseconds);

public sealed class StorageHealthRegistry
{
    private readonly ConcurrentDictionary<string,StorageHealthSnapshot> states=new(StringComparer.Ordinal);
    private static StorageHealthSnapshot Empty(string code)=>new(code,"Unknown",0,null,null,null,null);
    public StorageHealthSnapshot Get(string code)=>states.GetValueOrDefault(code)??Empty(code);
    public bool CanAttempt(string code)=>Get(code).OpenUntilUtc is not DateTimeOffset until || until<=DateTimeOffset.UtcNow;
    public void Success(string code,long? latency=null)
    {
        states.AddOrUpdate(code,_=>Empty(code) with { State="Healthy",LastSuccessUtc=DateTimeOffset.UtcNow,ProbeMilliseconds=latency },
            (_,old)=>old with { State="Healthy",ConsecutiveFailures=0,LastSuccessUtc=DateTimeOffset.UtcNow,
                OpenUntilUtc=null,ProbeMilliseconds=latency??old.ProbeMilliseconds });
    }
    public void Failure(string code)
    {
        states.AddOrUpdate(code,_=>Failed(Empty(code)),(_,old)=>Failed(old));
    }
    private static StorageHealthSnapshot Failed(StorageHealthSnapshot old)
    {
        var now=DateTimeOffset.UtcNow;
        var count=Math.Min(100,old.ConsecutiveFailures+1);
        return old with { State=count>=3?"Open":"Degraded",ConsecutiveFailures=count,LastFailureUtc=now,
            OpenUntilUtc=count>=3?now.AddSeconds(30):null };
    }
}
