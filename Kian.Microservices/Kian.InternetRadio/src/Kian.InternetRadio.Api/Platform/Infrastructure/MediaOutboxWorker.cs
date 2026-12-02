using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Api.Platform.Infrastructure;

public sealed class MediaOutboxWorker(IServiceScopeFactory scopes, ILogger<MediaOutboxWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(5));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try { await DispatchAsync(stoppingToken); }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            { logger.LogError(ex, "Media outbox dispatch failed"); }
        }
    }

    private async Task DispatchAsync(CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<MediaAssetDbContext>();
        var publisher = scope.ServiceProvider.GetRequiredService<IPlatformEventPublisher>();
        var now = DateTimeOffset.UtcNow;
        var ids = await db.Outbox.AsNoTracking().Where(x => x.PublishedUtc == null && x.NextAttemptUtc <= now &&
            (x.LeaseUntilUtc == null || x.LeaseUntilUtc < now)).OrderBy(x => x.CreatedUtc).Select(x => x.Id).Take(20).ToListAsync(ct);
        foreach (var id in ids)
        {
            var lease = Guid.NewGuid();
            now = DateTimeOffset.UtcNow;
            var acquired = await db.Outbox.Where(x => x.Id == id && x.PublishedUtc == null &&
                (x.LeaseUntilUtc == null || x.LeaseUntilUtc < now)).ExecuteUpdateAsync(s => s
                .SetProperty(x => x.LeaseId, (Guid?)lease).SetProperty(x => x.LeaseUntilUtc, (DateTimeOffset?)now.AddMinutes(2)), ct);
            if (acquired == 0) continue;
            var row = await db.Outbox.AsNoTracking().SingleAsync(x => x.Id == id, ct);
            try
            {
                await publisher.PublishAsync(new PlatformEvent(row.Id, row.TenantId, row.Type, row.CreatedUtc, row.Payload), ct);
                await db.Outbox.Where(x => x.Id == id && x.LeaseId == lease).ExecuteUpdateAsync(s => s
                    .SetProperty(x => x.PublishedUtc, (DateTimeOffset?)DateTimeOffset.UtcNow)
                    .SetProperty(x => x.LeaseId, (Guid?)null).SetProperty(x => x.LeaseUntilUtc, (DateTimeOffset?)null), ct);
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                logger.LogWarning(ex, "Outbox event {EventId} will be retried", id);
                await db.Outbox.Where(x => x.Id == id && x.LeaseId == lease).ExecuteUpdateAsync(s => s
                    .SetProperty(x => x.Attempts, x => x.Attempts + 1)
                    .SetProperty(x => x.NextAttemptUtc, DateTimeOffset.UtcNow.AddSeconds(Math.Min(300, 5 * Math.Pow(2, Math.Min(row.Attempts, 6)))))
                    .SetProperty(x => x.LeaseId, (Guid?)null).SetProperty(x => x.LeaseUntilUtc, (DateTimeOffset?)null), ct);
            }
        }
    }
}
