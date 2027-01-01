using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.Extensions.Caching.Memory;
using System.Security.Cryptography;

namespace Kian.InternetRadio.Api.Platform.Infrastructure;

// Dedicated bounded process-local cache; never shared with general application cache.
public sealed class SessionWatermarkCache(IConfiguration config,SessionSegmentWatermark renderer,IServiceProvider services) : IDisposable
{
    private readonly MemoryCache cache=new(new MemoryCacheOptions
    {
        SizeLimit=Math.Clamp(config.GetValue<long>("MediaProtection:WatermarkCacheMiB",128),16,1024)*1024*1024,
        ExpirationScanFrequency=TimeSpan.FromSeconds(30)
    });
    private readonly System.Threading.Lock gate=new();
    private readonly HashSet<string> inFlight=new(StringComparer.Ordinal);
    private readonly Dictionary<Guid,int> tenants=new();
    public async Task<byte[]?> RenderAsync(byte[] input,PlaybackSession session,Guid variant,string? rendition,string segment,CancellationToken ct,bool worker=false)
    {
        ct.ThrowIfCancellationRequested();
        if(session.AssetId is null || session.WatermarkCode is not {Length:32} code || !code.All(char.IsAsciiHexDigit) ||
            session.WatermarkPolicyRevision is null || session.ExpiresUtc<=DateTimeOffset.UtcNow)
            throw new InvalidDataException("Invalid cache scope.");
        // Include exact source bytes, so a mutated source cannot reuse a stale rendering.
        var hash=Convert.ToHexString(SHA256.HashData(input));
        var key=$"wm:v1:{session.TenantId:D}:{session.UserId}:{session.Id:D}:{session.AssetId:D}:{variant:D}:{session.WatermarkPolicyRevision:D}:{code}:{session.WatermarkOpacityPercent}:{session.WatermarkMoveIntervalSeconds}:{rendition??"root"}:{segment}:{hash}";
        var shared=config.GetValue<bool>("MediaProtection:DistributedWatermarkCacheEnabled")
            ?services.GetRequiredService<DistributedWatermarkCache>():null;
        if(shared is not null)
        {
            var hit=await shared.GetAsync(key,ct);
            if(hit is not null) return session.ExpiresUtc>DateTimeOffset.UtcNow?hit:null;
        }
        if(config.GetValue<bool>("MediaProtection:QueuedWatermarkEnabled") && !worker)
        {
            await services.GetRequiredService<WatermarkJobQueue>().SubmitAsync(session,variant,rendition,segment,hash,ct);
            return null;
        }
        var perTenant=Math.Clamp(config.GetValue("MediaProtection:WatermarkTenantConcurrency",1),1,8);
        var global=Math.Clamp(config.GetValue("MediaProtection:WatermarkConcurrency",2),1,8);
        lock(gate)
        {
            if(cache.TryGetValue<byte[]>(key,out var cached) && cached is not null) return cached;
            tenants.TryGetValue(session.TenantId,out var running);
            if(running>=perTenant || inFlight.Count>=global || !inFlight.Add(key)) return null;
            tenants[session.TenantId]=running+1;
        }
        try
        {
            return await RenderAdmittedAsync(input,session,segment,key,shared,ct);
        }
        finally
        {
            lock(gate)
            {
                inFlight.Remove(key);
                if(tenants[session.TenantId]<=1) tenants.Remove(session.TenantId);
                else tenants[session.TenantId]--;
            }
        }
    }
    private async Task<byte[]?> RenderAdmittedAsync(byte[] input,PlaybackSession session,string segment,string key,
        DistributedWatermarkCache? shared,CancellationToken ct)
    {
        var distributed=config.GetValue<bool>("MediaProtection:DistributedWatermarkAdmissionEnabled");
        var coordinator=distributed?services.GetRequiredService<DistributedWatermarkAdmission>():null;
        await using var lease=coordinator is null?null:await coordinator.TryAcquireAsync(session.TenantId,key,ct);
        if(distributed && lease is null) return null;
        if(shared is not null)
        {
            var hit=await shared.GetAsync(key,ct);
            if(hit is not null) return session.ExpiresUtc>DateTimeOffset.UtcNow?hit:null;
        }
        var bytes=await renderer.RenderAsync(input,session,segment,ct);
        if(bytes is null) return null;
        var ttl=TimeSpan.FromSeconds(Math.Clamp(config.GetValue("MediaProtection:WatermarkCacheSeconds",60),5,120));
        var expires=DateTimeOffset.UtcNow+ttl;
        if(expires>session.ExpiresUtc) expires=session.ExpiresUtc;
        ct.ThrowIfCancellationRequested();
        if(expires<=DateTimeOffset.UtcNow) return null;
        if(shared is not null) await shared.StoreAsync(session.TenantId,key,bytes,expires,ct);
        if(expires<=DateTimeOffset.UtcNow) return null;
        cache.Set(key,bytes,new MemoryCacheEntryOptions{Size=bytes.LongLength,AbsoluteExpiration=expires});
        return bytes;
    }

    public void Dispose()=>cache.Dispose();
}
