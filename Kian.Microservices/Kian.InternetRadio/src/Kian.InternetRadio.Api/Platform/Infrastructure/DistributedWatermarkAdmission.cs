using StackExchange.Redis;
using System.Security.Cryptography;
using System.Text;

namespace Kian.InternetRadio.Api.Platform.Infrastructure;

// A single Redis hash slot holds the complete admission state. Redis server time
// avoids differences between API host clocks.
public sealed class DistributedWatermarkAdmission(IConnectionMultiplexer redis,IConfiguration config)
{
    private const string AcquireScript="""
        local now=redis.call('TIME')
        local ms=tonumber(now[1])*1000+math.floor(tonumber(now[2])/1000)
        redis.call('ZREMRANGEBYSCORE',KEYS[1],'-inf',ms)
        redis.call('ZREMRANGEBYSCORE',KEYS[2],'-inf',ms)
        if redis.call('EXISTS',KEYS[3])==1 then return 0 end
        if redis.call('ZCARD',KEYS[1])>=tonumber(ARGV[2]) or redis.call('ZCARD',KEYS[2])>=tonumber(ARGV[3]) then return 0 end
        local expiry=ms+tonumber(ARGV[4])
        redis.call('SET',KEYS[3],ARGV[1],'PX',ARGV[4])
        redis.call('ZADD',KEYS[1],expiry,ARGV[1])
        redis.call('ZADD',KEYS[2],expiry,ARGV[1])
        redis.call('PEXPIRE',KEYS[1],tonumber(ARGV[4])*2)
        redis.call('PEXPIRE',KEYS[2],tonumber(ARGV[4])*2)
        return 1
        """;
    private const string ReleaseScript="""
        redis.call('ZREM',KEYS[1],ARGV[1])
        redis.call('ZREM',KEYS[2],ARGV[1])
        if redis.call('GET',KEYS[3])==ARGV[1] then redis.call('DEL',KEYS[3]) end
        return 1
        """;
    public async Task<Lease?> TryAcquireAsync(Guid tenant,string identity,CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var digest=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(identity)));
        RedisKey[] keys=["kian:{wm-admission}:global",$"kian:{{wm-admission}}:tenant:{tenant:N}",$"kian:{{wm-admission}}:job:{digest}"];
        var token=Guid.NewGuid().ToString("N");
        var global=Math.Clamp(config.GetValue("MediaProtection:DistributedWatermarkConcurrency",8),1,128);
        var perTenant=Math.Clamp(config.GetValue("MediaProtection:DistributedWatermarkTenantConcurrency",2),1,32);
        var db=redis.GetDatabase();
        var result=await db.ScriptEvaluateAsync(AcquireScript,keys,[token,global,perTenant,120000]);
        if((long)result!=1) return null;
        var lease=new Lease(db,keys,token);
        if(ct.IsCancellationRequested)
        {
            await lease.DisposeAsync();
            ct.ThrowIfCancellationRequested();
        }
        return lease;
    }
    public sealed class Lease(IDatabase db,RedisKey[] keys,string token) : IAsyncDisposable
    {
        private int released;
        public async ValueTask DisposeAsync()
        {
            if(Interlocked.Exchange(ref released,1)!=0) return;
            try { await db.ScriptEvaluateAsync(ReleaseScript,keys,[token]); }
            catch(RedisException) { /* Expiration recovers abandoned admission. */ }
        }
    }
}
