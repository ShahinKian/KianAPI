using StackExchange.Redis;
using System.Security.Cryptography;
using System.Text;

namespace Kian.InternetRadio.Api.Platform.Infrastructure;

// Reserve a bounded number of outstanding jobs, independent of render permits.
public sealed class WatermarkQueueReservation(IConnectionMultiplexer redis,IConfiguration config)
{
    private static RedisKey[] Keys(WatermarkJob job)
    {
        var digest=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(WatermarkJobQueue.Identity(job))));
        return ["kian:{wm-queue}:global",$"kian:{{wm-queue}}:tenant:{job.TenantId:N}",$"kian:{{wm-queue}}:job:{digest}"];
    }
    private const string ReserveScript="""
        local now=redis.call('TIME')
        local ms=tonumber(now[1])*1000+math.floor(tonumber(now[2])/1000)
        redis.call('ZREMRANGEBYSCORE',KEYS[1],'-inf',ms)
        redis.call('ZREMRANGEBYSCORE',KEYS[2],'-inf',ms)
        if redis.call('EXISTS',KEYS[3])==1 then return 0 end
        if redis.call('ZCARD',KEYS[1])>=tonumber(ARGV[2]) or redis.call('ZCARD',KEYS[2])>=tonumber(ARGV[3]) then return 0 end
        redis.call('SET',KEYS[3],ARGV[1],'PX',90000)
        redis.call('ZADD',KEYS[1],ms+90000,ARGV[1])
        redis.call('ZADD',KEYS[2],ms+90000,ARGV[1])
        redis.call('PEXPIRE',KEYS[1],180000)
        redis.call('PEXPIRE',KEYS[2],180000)
        return 1
        """;
    private const string ReleaseScript="""
        redis.call('ZREM',KEYS[1],ARGV[1])
        redis.call('ZREM',KEYS[2],ARGV[1])
        if redis.call('GET',KEYS[3])==ARGV[1] then redis.call('DEL',KEYS[3]) end
        return 1
        """;
    public async Task<bool> ReserveAsync(WatermarkJob job,CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var global=Math.Clamp(config.GetValue("MediaProtection:WatermarkOutstandingJobs",500),1,1000);
        var tenant=Math.Clamp(config.GetValue("MediaProtection:WatermarkTenantOutstandingJobs",20),1,100);
        return (long)await redis.GetDatabase().ScriptEvaluateAsync(ReserveScript,Keys(job),[job.ReservationId.ToString("N"),global,tenant])==1;
    }
    public async Task<bool> IsCurrentAsync(WatermarkJob job,CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var value=await redis.GetDatabase().StringGetAsync(Keys(job)[2]);
        return value==job.ReservationId.ToString("N");
    }
    public async Task ReleaseAsync(WatermarkJob job)
    {
        try { await redis.GetDatabase().ScriptEvaluateAsync(ReleaseScript,Keys(job),[job.ReservationId.ToString("N")]); }
        catch(RedisException) { /* TTL releases abandoned reservations. */ }
    }
}
