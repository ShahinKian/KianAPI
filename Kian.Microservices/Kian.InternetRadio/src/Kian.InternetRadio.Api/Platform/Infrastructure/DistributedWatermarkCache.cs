using StackExchange.Redis;
using System.Security.Cryptography;
using System.Text;

namespace Kian.InternetRadio.Api.Platform.Infrastructure;

// Dedicated Redis hash slot, bounded logical bytes and entry count. Expired entries
// are removed from accounting atomically before reads and admissions.
public sealed class DistributedWatermarkCache(IConnectionMultiplexer redis,IConfiguration config)
{
    private const string Script="""
        local now=redis.call('TIME')
        local ms=tonumber(now[1])*1000+math.floor(tonumber(now[2])/1000)
        local expired=redis.call('ZRANGEBYSCORE',KEYS[2],'-inf',ms,'LIMIT',0,512)
        for _,id in ipairs(expired) do
            local meta=redis.call('HGET',KEYS[3],id)
            if meta then
                local tenant,size=string.match(meta,'^([^:]+):(%d+)$')
                if tenant and size then
                    redis.call('HINCRBY',KEYS[4],tenant,-tonumber(size))
                    redis.call('HINCRBY',KEYS[4],'total',-tonumber(size))
                    if tonumber(redis.call('HGET',KEYS[4],tenant) or '0')<=0 then redis.call('HDEL',KEYS[4],tenant) end
                end
            end
            redis.call('HDEL',KEYS[1],id)
            redis.call('HDEL',KEYS[3],id)
            redis.call('ZREM',KEYS[2],id)
        end
        local id=ARGV[2]
        local deadline=redis.call('ZSCORE',KEYS[2],id)
        if ARGV[1]=='get' then
            if deadline and tonumber(deadline)>ms then return redis.call('HGET',KEYS[1],id) end
            return false
        end
        if deadline then return 0 end
        local size=string.len(ARGV[4])
        local total=tonumber(redis.call('HGET',KEYS[4],'total') or '0')
        local tenantBytes=tonumber(redis.call('HGET',KEYS[4],ARGV[3]) or '0')
        if size<=0 or total+size>tonumber(ARGV[6]) or tenantBytes+size>tonumber(ARGV[7]) or redis.call('ZCARD',KEYS[2])>=tonumber(ARGV[8]) then return 0 end
        redis.call('HSET',KEYS[1],id,ARGV[4])
        redis.call('HSET',KEYS[3],id,ARGV[3]..':'..size)
        redis.call('ZADD',KEYS[2],ms+tonumber(ARGV[5]),id)
        redis.call('HINCRBY',KEYS[4],ARGV[3],size)
        redis.call('HINCRBY',KEYS[4],'total',size)
        return 1
        """;
    private static readonly RedisKey[] Keys=["kian:{wm-cache-v1}:data","kian:{wm-cache-v1}:expiry","kian:{wm-cache-v1}:meta","kian:{wm-cache-v1}:usage"];
    private static string Digest(string identity)=>Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(identity)));
    public async Task<byte[]?> GetAsync(string identity,CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var result=await redis.GetDatabase().ScriptEvaluateAsync(Script,Keys,["get",Digest(identity)]);
        ct.ThrowIfCancellationRequested();
        if(result.IsNull) return null;
        var packed=(byte[]?)result;
        if(packed is null || packed.Length<=32 || packed.Length>33554464) throw new InvalidDataException("Invalid cache envelope.");
        var payload=packed.AsSpan(32).ToArray();
        if(!CryptographicOperations.FixedTimeEquals(packed.AsSpan(0,32),SHA256.HashData(payload)))
            throw new InvalidDataException("Cache integrity mismatch.");
        return payload;
    }
    public async Task StoreAsync(Guid tenant,string identity,byte[] bytes,DateTimeOffset expires,CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var limit=Math.Clamp(config.GetValue("MediaProtection:DistributedWatermarkEntryMiB",4),1,32)*1024*1024;
        if(bytes.Length<=0 || bytes.Length>limit) return;
        var ttl=(long)Math.Min(120000,(expires-DateTimeOffset.UtcNow).TotalMilliseconds);
        if(ttl<=0) return;
        var packed=new byte[bytes.Length+32];
        SHA256.HashData(bytes).CopyTo(packed,0);
        bytes.CopyTo(packed,32);
        var global=Math.Clamp(config.GetValue<long>("MediaProtection:DistributedWatermarkCacheMiB",256),16,2048)*1024*1024;
        var perTenant=Math.Clamp(config.GetValue<long>("MediaProtection:DistributedWatermarkTenantCacheMiB",32),4,512)*1024*1024;
        var entries=Math.Clamp(config.GetValue("MediaProtection:DistributedWatermarkCacheEntries",4096),64,16384);
        await redis.GetDatabase().ScriptEvaluateAsync(Script,Keys,["put",Digest(identity),tenant.ToString("N"),packed,ttl,global,perTenant,entries]);
        ct.ThrowIfCancellationRequested();
    }
    public async Task SweepAsync(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await redis.GetDatabase().ScriptEvaluateAsync(Script,Keys,["get","__sweep__"]);
    }
}
