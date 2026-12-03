using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Api.Platform.Infrastructure;

public sealed class DerivativeReservationService(IServiceScopeFactory scopes, IConfiguration configuration)
{
    public async Task<long> ReserveAsync(Guid tenant,Guid asset,Guid lease,long duration,int? width,int? height,
        string contentType,CancellationToken ct,int audioTracks=1,int subtitleTracks=0)
    {

        var budget=0L;
        if (configuration.GetValue<bool>("MediaWorker:HlsEnabled") && duration>0)
        {
            var rate=contentType.StartsWith("video/",StringComparison.Ordinal)
                ? HlsRenditionProfile.Select(width??0,height??0,
                    Math.Clamp(configuration.GetValue("MediaWorker:MaxVideoHeight",1080),360,1080)).Sum(p=>(long)p.Bandwidth)
                : 160000L;
            if (configuration.GetValue<bool>("MediaWorker:MultipleAudioEnabled")) rate+=160000L*Math.Min(audioTracks,8);
            budget=checked((long)Math.Ceiling(duration/1000d*rate/8d*1.25)+1024*1024);
            if (configuration.GetValue<bool>("MediaWorker:SubtitlesEnabled")) budget=checked(budget+Math.Min(subtitleTracks,8)*16L*1024*1024);
        }
        if (configuration.GetValue<bool>("MediaWorker:PreviewsEnabled")) budget=checked(budget+5*1024*1024);
        await using var scope=scopes.CreateAsyncScope();
        var db=scope.ServiceProvider.GetRequiredService<MediaAssetDbContext>();
        var quota=scope.ServiceProvider.GetRequiredService<MediaStorageQuota>();
        var limit=await quota.LimitAsync(tenant,ct);
        await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
        var row=await db.Assets.SingleOrDefaultAsync(x=>x.TenantId==tenant && x.Id==asset &&
            x.ProcessingLeaseId==lease && (x.Status=="Uploaded" || (x.Status=="Ready" && x.ReprocessRequested)),ct);
        if (row is null) throw new InvalidOperationException("Processing lease lost.");
        // Retain previous reservation on interrupted attempts until reconciliation.
        // Each new attempt can leave additional objects; account for the full new output budget.
        var required=checked(budget+row.ReservedDerivativeBytes);
        var additional=required-row.ReservedDerivativeBytes;
        if (additional>0 && !await quota.CanReserveAsync(db,tenant,additional,limit,ct))
            throw new InvalidOperationException("Derivative quota exceeded.");
        if (!await StorageAdmission.FitsAsync(db,row.StorageLocationCode,additional,ct,newAsset:false))
            throw new InvalidOperationException("Storage location capacity exceeded.");
        row.ReservedDerivativeBytes=required;
        await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
        return required;
    }
}
