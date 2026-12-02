using System.Text.Json;
using Microsoft.Extensions.Caching.Distributed;

namespace Kian.InternetRadio.Api.Platform.Infrastructure;

public sealed class TenantCache(IDistributedCache cache)
{
    private static string Key(Guid tenant, string purpose, Guid id) =>
        $"kian:v1:{tenant:N}:{purpose}:{id:N}";

    public async Task<T?> GetAsync<T>(Guid tenant, string purpose, Guid id, CancellationToken ct)
    {
        var value = await cache.GetStringAsync(Key(tenant, purpose, id), ct);
        return value is null ? default : JsonSerializer.Deserialize<T>(value);
    }

    public Task SetAsync<T>(Guid tenant, string purpose, Guid id, T value, TimeSpan ttl, CancellationToken ct) =>
        cache.SetStringAsync(Key(tenant, purpose, id), JsonSerializer.Serialize(value),
            new DistributedCacheEntryOptions { AbsoluteExpirationRelativeToNow = ttl }, ct);

    public Task RemoveAsync(Guid tenant, string purpose, Guid id, CancellationToken ct) =>
        cache.RemoveAsync(Key(tenant, purpose, id), ct);
}
