using System.Security.Cryptography;

namespace Kian.InternetRadio.Api.Platform.Infrastructure;

// Process-local only. Never persist derived keys or put them in Redis.
public sealed class HlsDerivedKeyCache(IConfiguration config) : IDisposable
{
    private sealed record Entry(byte[] Key,DateTimeOffset ExpiresUtc,string Version,Guid Tenant,Guid Session);
    private readonly Dictionary<string,Entry> entries=new(StringComparer.Ordinal);
    private readonly Dictionary<Guid,int> tenantCounts=new();
    private readonly HashSet<string> pending=new(StringComparer.Ordinal);
    private readonly System.Threading.Lock gate=new();
    private bool disposed;

    public async Task<byte[]> GetAsync(byte[] context,string version,Guid tenant,Guid session,DateTimeOffset sessionExpiry,
        Func<CancellationToken,Task<byte[]>> derive,CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if(!config.GetValue<bool>("MediaProtection:HlsKeys:DerivedCacheEnabled")) return await derive(ct);
        var id=Convert.ToHexString(SHA256.HashData(context));
        var now=DateTimeOffset.UtcNow;
        if(sessionExpiry<=now) throw new InvalidOperationException("Playback session expired.");
        var global=Math.Clamp(config.GetValue("MediaProtection:HlsKeys:DerivedCacheEntries",4096),64,32768);
        var perTenant=Math.Clamp(config.GetValue("MediaProtection:HlsKeys:DerivedCacheTenantEntries",256),8,4096);
        var maxPending=Math.Clamp(config.GetValue("MediaProtection:HlsKeys:DerivedCachePending",32),1,256);
        lock(gate)
        {
            ObjectDisposedException.ThrowIf(disposed,this);
            if(entries.TryGetValue(id,out var hit))
            {
                if(hit.ExpiresUtc>now && string.Equals(hit.Version, version, StringComparison.Ordinal) && hit.Tenant==tenant && hit.Session==session)
                    return hit.Key.ToArray();
                Remove(id,hit);
            }
            if(pending.Count>=maxPending || !pending.Add(id))
                throw new InvalidOperationException("Key derivation busy.");
        }
        byte[]? key=null;
        try
        {
            key=await derive(ct);
            ct.ThrowIfCancellationRequested();
            if(key.Length!=16) throw new InvalidDataException("Invalid derived key.");
            now=DateTimeOffset.UtcNow;
            if(sessionExpiry<=now) throw new InvalidOperationException("Playback session expired.");
            var expiry=now.AddSeconds(Math.Clamp(config.GetValue("MediaProtection:HlsKeys:DerivedCacheSeconds",15),1,30));
            if(expiry>sessionExpiry) expiry=sessionExpiry;
            lock(gate)
            {
                ObjectDisposedException.ThrowIf(disposed,this);
                SweepLocked(now);
                tenantCounts.TryGetValue(tenant,out var count);
                if(entries.Count<global && count<perTenant)
                {
                    entries.Add(id,new Entry(key.ToArray(),expiry,version,tenant,session));
                    tenantCounts[tenant]=count+1;
                }
            }
            var result=key; key=null; return result;
        }
        finally
        {
            if(key is not null) CryptographicOperations.ZeroMemory(key);
            lock(gate) pending.Remove(id);
        }
    }

    private void Remove(string id,Entry entry)
    {
        entries.Remove(id);
        CryptographicOperations.ZeroMemory(entry.Key);
        if(tenantCounts[entry.Tenant]<=1) tenantCounts.Remove(entry.Tenant);
        else tenantCounts[entry.Tenant]--;
    }
    private void SweepLocked(DateTimeOffset now)
    {
        foreach(var item in entries.Where(x=>x.Value.ExpiresUtc<=now).ToArray()) Remove(item.Key,item.Value);
    }
    public void Sweep()
    {
        lock(gate) if(!disposed) SweepLocked(DateTimeOffset.UtcNow);
    }
    public void Dispose()
    {
        lock(gate)
        {
            disposed=true;
            foreach(var entry in entries.Values) CryptographicOperations.ZeroMemory(entry.Key);
            entries.Clear(); tenantCounts.Clear(); pending.Clear();
        }
    }
}

public sealed class HlsDerivedKeyCacheSweeper(HlsDerivedKeyCache cache) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer=new PeriodicTimer(TimeSpan.FromSeconds(2));
        while(await timer.WaitForNextTickAsync(stoppingToken)) cache.Sweep();
    }
}
