using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Api.Platform.Infrastructure;

public sealed class ExpiredMultipartWorker(IServiceScopeFactory scopes, MediaStorageRouter router,
    ILogger<ExpiredMultipartWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(5));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try { await SweepAsync(stoppingToken); }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            // Deliberate redaction: provider/DB exceptions may include credentials or signed URLs.
#pragma warning disable S6667
            { logger.LogWarning("Multipart sweep failed: {ErrorType}", ex.GetType().Name); }
#pragma warning restore S6667
        }
    }

    private async Task SweepAsync(CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<MediaAssetDbContext>();
        var cutoff = DateTimeOffset.UtcNow.AddMinutes(-10);
        var candidates = await db.MultipartUploads.AsNoTracking().Where(x => x.ExpiresUtc < cutoff && x.ServerSourceSha256==null)
            .OrderBy(x => x.ExpiresUtc).Take(100).Select(x => new { x.TenantId, x.AssetId }).ToListAsync(ct);
        foreach (var candidate in candidates)
        {
            db.ChangeTracker.Clear();
            try
            {
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
                timeout.CancelAfter(TimeSpan.FromSeconds(30));
                var token = timeout.Token;
                await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, token);
                var upload = await db.MultipartUploads.SingleOrDefaultAsync(x => x.TenantId == candidate.TenantId &&
                    x.AssetId == candidate.AssetId && x.ExpiresUtc < cutoff && x.ServerSourceSha256==null, token);
                if (upload is null) continue;
                var asset = await db.Assets.SingleOrDefaultAsync(x => x.TenantId == upload.TenantId &&
                    x.Id == upload.AssetId && x.Status == "Pending", token);
                if (asset is null) continue;
                var target=router.Resolve(asset.StorageLocationCode);
                var store=new MultipartMediaStore(target.Client,target.Options);
                var actualSize = await store.ObjectSizeAsync(upload.TenantId, upload.AssetId, token);
                if (actualSize.HasValue)
                {
                    if (actualSize.Value != asset.SizeBytes || !string.Equals(asset.StorageKey, MultipartMediaStore.Key(asset.TenantId,asset.Id), StringComparison.Ordinal))
                    {
                        asset.Status = "Rejected";
                        asset.ProcessingError = "RecoveredObjectMismatch";
                    }
                    else
                    {
                        asset.Status = "Uploaded";
                        var now = DateTimeOffset.UtcNow;
                        db.Outbox.Add(new MediaOutbox
                        {
                            TenantId = asset.TenantId, Type = "media.uploaded", CreatedUtc = now, NextAttemptUtc = now,
                            Payload = System.Text.Json.JsonSerializer.Serialize(new { assetId = asset.Id, contentId = asset.ContentId })
                        });
                    }
                    db.MultipartUploads.Remove(upload);
                    await db.SaveChangesAsync(token);
                    await tx.CommitAsync(token);
                    continue;
                }
                try { await store.AbortAsync(upload.TenantId, upload.AssetId, upload.UploadId, token); }
                catch (Amazon.S3.AmazonS3Exception ex) when (string.Equals(ex.ErrorCode, "NoSuchUpload", StringComparison.Ordinal)) { /* Already aborted or completed; cleanup is idempotent. */ }
                asset.Status = "Rejected";
                db.MultipartUploads.Remove(upload);
                await db.SaveChangesAsync(token);
                await tx.CommitAsync(token);
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            // Deliberate redaction: provider/DB exceptions may include credentials or signed URLs.
#pragma warning disable S6667
            { logger.LogWarning("Expired upload cleanup failed for {AssetId}: {ErrorType}", candidate.AssetId, ex.GetType().Name); }
#pragma warning restore S6667
        }
    }
}
